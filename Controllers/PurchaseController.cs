using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StockMind.Data;
using StockMind.Models;
using StockMind.Models.Database;
using StockMind.Services;

namespace StockMind.Controllers;

[Authorize(Roles = "seller")]
public sealed class PurchaseController(StockMindDb db, IWebHostEnvironment environment,
    SellerAiContextService aiContext, LocalSellerAiService ai, DemandForecastService forecasts) : StockController
{
    private IQueryable<AdvisorAnalysis> Mine => db.AdvisorAnalyses.AsNoTracking().Where(a => a.Seller.UserId == UserId);

    public async Task<IActionResult> Index(long? analysisId, long? productId, long? locationId, int horizonDays = 30)
    {
        var sellerId = await SellerSubscriptions.SellerId(db, UserId);
        if (!await SellerSubscriptions.CanUseAi(db, sellerId, environment.IsDevelopment())) return ChoosePlan();
        if (analysisId is long id)
        {
            var row = await Mine.SingleOrDefaultAsync(a => a.AnalysisId == id);
            if (row is null) return NotFound();
            var scenario = PurchaseScenario.Read(row.AnalysisJson);
            return await Show(new PurchaseForm
            {
                ProductName = row.ProductName, CategoryId = row.CategoryId ?? 0, Quantity = row.PurchaseQuantity ?? 1,
                UnitCost = row.PurchaseUnitCost ?? 0, SellingPrice = row.ExpectedSellingPrice ?? 0,
                StoreLocation = row.StoreLocation, StoreType = row.StoreType, TargetCustomers = row.TargetCustomers,
                VisitorsPerDay = row.VisitorsPerDay, Season = scenario?.Season, SimilarSales = scenario?.SimilarSales,
                SimilarStock = scenario?.SimilarStock, ProductId = scenario?.ProductId, LocationId = scenario?.LocationId,
                SupplierLeadTimeDays = scenario?.SupplierLeadTimeDays is > 0 ? scenario.SupplierLeadTimeDays : 14,
                ForecastHorizonDays = scenario?.ForecastHorizonDays is 7 or 30 or 60 or 90 ? scenario.ForecastHorizonDays : 30
            });
        }

        var store = await db.SellerProfiles.AsNoTracking().SingleAsync(s => s.UserId == UserId);
        var form = new PurchaseForm
        {
            StoreLocation = string.Join(", ", new[] { store.LocationDetails, store.City, store.Country }.Where(s => !string.IsNullOrWhiteSpace(s))),
            StoreType = store.StoreType, TargetCustomers = store.TargetCustomers, VisitorsPerDay = store.AverageVisitorsPerDay,
            LocationId = locationId, ForecastHorizonDays = horizonDays is 7 or 30 or 60 or 90 ? horizonDays : 30
        };
        if (productId is long selectedProductId)
        {
            var product = await db.Products.AsNoTracking().Where(p => p.ProductId == selectedProductId && p.Seller.UserId == UserId && p.Status != "archived")
                .Include(p => p.Inventory).Include(p => p.Listings).SingleOrDefaultAsync();
            if (product is null) return NotFound();
            var listing = product.Listings.OrderByDescending(l => l.ListingId).FirstOrDefault();
            form.ProductId = product.ProductId;
            form.ProductName = product.ProductName;
            form.CategoryId = product.CategoryId;
            form.UnitCost = product.Inventory?.UnitCost ?? 0;
            form.SellingPrice = listing is null ? 0 : Commerce.Price(listing) / Commerce.UnitsPerPurchase(listing);
        }
        return await Show(form);
    }

    [HttpPost, RequestSizeLimit(1_700_000)]
    public async Task<IActionResult> Index(PurchaseForm form, CancellationToken cancellationToken)
    {
        var sellerId = await SellerSubscriptions.SellerId(db, UserId, cancellationToken);
        if (!await SellerSubscriptions.CanUseAi(db, sellerId, environment.IsDevelopment(), cancellationToken)) return ChoosePlan();
        Product? selectedProduct = null;
        if (form.ProductId is long productId)
        {
            selectedProduct = await db.Products.AsNoTracking().Include(p => p.Inventory).Include(p => p.Listings)
                .SingleOrDefaultAsync(p => p.ProductId == productId && p.SellerId == sellerId && p.Status != "archived", cancellationToken);
            if (selectedProduct is null) return NotFound();
            form.ProductName = selectedProduct.ProductName;
            form.CategoryId = selectedProduct.CategoryId;
            ModelState.Remove(nameof(form.ProductName));
            ModelState.Remove(nameof(form.CategoryId));
        }
        if (form.LocationId is long locationId && !await db.SellerLocations.AnyAsync(l => l.LocationId == locationId
                && l.SellerId == sellerId && l.IsActive, cancellationToken))
            ModelState.AddModelError(nameof(form.LocationId), "Choose an active location that belongs to your store.");
        if (!await db.Categories.AnyAsync(c => c.CategoryId == form.CategoryId && c.IsActive, cancellationToken))
            ModelState.AddModelError(nameof(form.CategoryId), "Choose an active category.");
        var (photo, type) = await SellerAnalysisPhoto.ReadAsync(form.Photo, cancellationToken);
        if (form.Photo is not null && type is null)
            ModelState.AddModelError(nameof(form.Photo), "Choose a JPG, PNG or WEBP image up to 1.5 MB.");
        if (!ModelState.IsValid) return await Show(form);

        var store = await aiContext.LoadAsync(sellerId, form.CategoryId, cancellationToken);
        DemandForecastReport? forecast = null;
        if (selectedProduct is not null)
        {
            forecast = await forecasts.BuildAsync(sellerId, selectedProduct.ProductId, form.LocationId,
                form.ForecastHorizonDays, cancellationToken);
            if (forecast is null) return NotFound();
        }
        var forecast30 = selectedProduct is null ? null
            : await forecasts.BuildAsync(sellerId, selectedProduct.ProductId, form.LocationId, 30, cancellationToken);
        var currentFree = forecast30 is null ? 0 : Math.Max(0, forecast30.Available - forecast30.Reserved);
        var incoming = forecast30?.Incoming ?? 0;
        var leadDemand = forecast30?.SalesLast30Days is int recent && forecast30.HasSalesEvidence
            ? (int)Math.Clamp(Math.Ceiling(recent * (form.SupplierLeadTimeDays / 30d)), 0, 1_000_000) : (int?)null;
        var monthlyDemand = forecast30?.SalesLast30Days is int recentUnits && forecast30.HasSalesEvidence
            ? Math.Clamp(recentUnits, 0, 1_000_000) : (int?)null;
        var suggestedOrder = monthlyDemand is int monthly
            ? (int)Math.Clamp(Math.Ceiling(monthly * 1.2d) - currentFree - incoming, 0, form.Quantity)
            : (int?)null;
        PurchaseAiResult recommendation;
        try
        {
            recommendation = await ai.AnalyzePurchaseAsync(store, new PurchaseAiRequest(
                form.ProductName.Trim(), form.UnitCost, form.SellingPrice, form.Quantity,
                form.Season, form.SimilarSales, form.SimilarStock, form.VisitorsPerDay,
                forecast30?.Available, forecast30?.Reserved, forecast30?.Incoming, monthlyDemand, 30,
                forecast30?.EvidenceMessage,
                form.LocationId is long picked ? await db.SellerLocations.Where(l => l.LocationId == picked && l.SellerId == sellerId).Select(l => l.Name).SingleOrDefaultAsync(cancellationToken) : "All locations"), cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            ModelState.AddModelError("", $"Local AI analysis failed. No free trial was used. {ex.Message}");
            return await Show(form);
        }
        catch (HttpRequestException)
        {
            ModelState.AddModelError("", "Could not connect to local Ollama. Start Ollama and retry. No free trial was used.");
            return await Show(form);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            ModelState.AddModelError("", "Local Ollama took too long to respond. No free trial was used; please retry.");
            return await Show(form);
        }

        var margin = (form.SellingPrice - form.UnitCost) / form.SellingPrice;
        var estimatedUnits = forecast30 is not null ? monthlyDemand : (int?)null;
        // Ollama explains the evidence; forecast numbers and order quantities come from server-side data.
        var starting = forecast30 is not null ? suggestedOrder : (int?)null;
        var confidence = forecast30 is { HasSalesEvidence: true }
            ? Math.Clamp(recommendation.Confidence, 0, 100) : (int?)null;
        var reasoning = Limit(recommendation.Reasoning, 1200);
        var action = margin <= 0 ? "Revise cost or selling price"
            : forecast30 is { HasSalesEvidence: true } && suggestedOrder is int orderQuantity
                ? orderQuantity == 0
                    ? "Pause this purchase; current and incoming stock cover the evidence-based plan"
                    : orderQuantity < form.Quantity
                        ? $"Test a smaller order of {orderQuantity:N0} units, then review sales again"
                        : $"Reorder up to {orderQuantity:N0} units based on recorded sales"
                : Limit(recommendation.Recommendation, 240);
        if (IsPlaceholder(action))
            action = estimatedUnits is null
                ? "Validate demand before committing to the full quantity"
                : "Compare the planned quantity with the demand estimate";
        var risk = margin <= 0 ? 95 : Math.Clamp(recommendation.RiskScore, 0, 100);
        var scenario = new PurchaseScenario(form.Season, form.SimilarSales, form.SimilarStock,
            estimatedUnits, starting, reasoning, confidence, ai.Model)
        {
            DemandEvidence = forecast?.EvidenceMessage ?? Limit(recommendation.DemandEvidence, 900),
            FinancialAssessment = Limit(recommendation.FinancialAssessment, 900),
            KeyRisks = NormalizeItems(recommendation.KeyRisks, 3, 220),
            NextSteps = NormalizeItems(recommendation.NextSteps, 4, 220),
            CategoryUnitsSoldLast90Days = store.CategoryUnitsSoldLast90Days,
            CategoryStockOnHand = store.CategoryStockOnHand,
            StoreVisitorsPerDay = form.VisitorsPerDay ?? store.AverageVisitorsPerDay,
            ProductId = selectedProduct?.ProductId, LocationId = form.LocationId,
            SupplierLeadTimeDays = form.SupplierLeadTimeDays, ForecastHorizonDays = form.ForecastHorizonDays,
            SuggestedOrderQuantity = starting, AvailableAtLocation = forecast?.Available,
            ReservedAtLocation = forecast?.Reserved, IncomingAtLocation = forecast?.Incoming,
            DemandDuringLeadTime = leadDemand, Forecast = forecast
        };
        var row = new AdvisorAnalysis
        {
            SellerId = sellerId, ProductName = form.ProductName.Trim(), CategoryId = form.CategoryId,
            PurchaseQuantity = form.Quantity, PurchaseUnitCost = form.UnitCost, ExpectedSellingPrice = form.SellingPrice,
            StoreLocation = form.LocationId is long locationKey
                ? await db.SellerLocations.Where(l => l.LocationId == locationKey && l.SellerId == sellerId).Select(l => l.Name).SingleAsync(cancellationToken)
                : form.StoreLocation, BusinessCategory = store.BusinessCategory,
            StoreType = form.StoreType, TargetCustomers = form.TargetCustomers,
            VisitorsPerDay = form.VisitorsPerDay, Photo = photo, PhotoType = type,
            Recommendation = action,
            RiskScore = risk,
            AnalysisJson = JsonSerializer.Serialize(scenario)
        };
        await using var transaction = await Commerce.Lock(db);
        if (!await SellerSubscriptions.ConsumeAiTrial(db, sellerId, environment.IsDevelopment(), cancellationToken))
            return ChoosePlan();
        db.AdvisorAnalyses.Add(row);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return RedirectToAction(nameof(Report), new { id = row.AnalysisId });
    }

    public async Task<IActionResult> Report(long id)
    {
        var row = await Mine.Include(a => a.Category).SingleOrDefaultAsync(a => a.AnalysisId == id);
        if (row is null) return NotFound();
        ViewBag.Scenario = PurchaseScenario.Read(row.AnalysisJson);
        return View(row);
    }

    public async Task<IActionResult> Download(long id)
    {
        var row = await Mine.SingleOrDefaultAsync(a => a.AnalysisId == id);
        if (row is null) return NotFound();
        var scenario = PurchaseScenario.Read(row.AnalysisJson);
        var action = IsPlaceholder(row.Recommendation)
            ? "Validate demand before committing to the full quantity"
            : row.Recommendation;
        var forecastSummary = scenario?.Forecast is { } f
            ? $"\nForecast summary (final section)\nProduct: {f.ProductName}\nScope: {f.ScopeName}\nHorizon: {f.HorizonDays} days\nDelivered sales in 30 days: {f.SalesLast30Days?.ToString() ?? "Unknown"}\nAvailable: {f.Available}; reserved: {f.Reserved}; incoming: {f.Incoming}\nScenario range: {f.ForecastLow?.ToString() ?? "Unavailable"}–{f.ForecastHigh?.ToString() ?? "Unavailable"}\nMidpoint: {f.ForecastMidpoint?.ToString() ?? "Not available"}\n{f.EvidenceMessage}\nRange is a planning scenario, not a confidence interval."
            : "\nForecast summary (final section)\nNo product-specific delivered-sales forecast was saved.";
        var report = $"Stock Mind purchase analysis\n{row.ProductName}\nPlanned quantity (seller input): {row.PurchaseQuantity}\nUnit cost: {row.PurchaseUnitCost:N2} JOD\nExpected unit price: {row.ExpectedSellingPrice:N2} JOD\nGross profit per unit: {((row.ExpectedSellingPrice ?? 0) - (row.PurchaseUnitCost ?? 0)):N2} JOD\nEstimated investment: {((row.PurchaseQuantity ?? 0) * (row.PurchaseUnitCost ?? 0)):N2} JOD\nExpected revenue if all planned units sell: {((row.PurchaseQuantity ?? 0) * (row.ExpectedSellingPrice ?? 0)):N2} JOD\nExpected gross profit if all planned units sell: {((row.PurchaseQuantity ?? 0) * ((row.ExpectedSellingPrice ?? 0) - (row.PurchaseUnitCost ?? 0))):N2} JOD\nSuggested purchase quantity: {scenario?.SuggestedOrderQuantity?.ToString() ?? scenario?.Starting?.ToString() ?? "Not enough evidence"}\nRecommendation: {action}\nDemand evidence: {scenario?.DemandEvidence ?? "Not saved"}\nFinancial assessment: {scenario?.FinancialAssessment ?? "Calculated from the supplied cost and selling price; excludes fees and other expenses."}\nKey risks: {string.Join("; ", scenario?.KeyRisks ?? [])}\nNext steps: {string.Join("; ", scenario?.NextSteps ?? [])}\nLocal model: {scenario?.Model ?? "Unknown"}\nModel confidence: {scenario?.Confidence?.ToString() ?? "Unknown"}%\nAssessment: {scenario?.Reasoning ?? "No explanation saved."}\nEstimates use the seller's store context and available sales data; they are not a guarantee.{forecastSummary}";
        return File(Encoding.UTF8.GetBytes(report), "text/plain; charset=utf-8", $"stockmind-purchase-{id}.txt");
    }

    public async Task<IActionResult> Photo(long id)
    {
        var image = await Mine.Where(a => a.AnalysisId == id).Select(a => new { a.Photo, a.PhotoType }).SingleOrDefaultAsync();
        if (image?.Photo is null || image.PhotoType is null) return NotFound();
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers.CacheControl = "private, no-store";
        return File(image.Photo, image.PhotoType);
    }

    private async Task<IActionResult> Show(PurchaseForm form)
    {
        var sellerId = await SellerSubscriptions.SellerId(db, UserId);
        ViewBag.FreeTrialsRemaining = await SellerSubscriptions.FreeTrialsRemaining(db, sellerId);
        ViewBag.PremiumActive = await SellerSubscriptions.HasPremium(db, sellerId, DateTime.UtcNow, environment.IsDevelopment());
        ViewBag.Categories = await db.Categories.AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.CategoryName).ToListAsync();
        ViewBag.Products = await db.Products.AsNoTracking().Where(p => p.SellerId == sellerId && p.Status != "archived")
            .OrderBy(p => p.ProductName).Select(p => new SellerProductOption(p.ProductId, p.ProductName, p.Sku, p.CategoryId, p.Category.CategoryName)).ToListAsync();
        ViewBag.Locations = await db.SellerLocations.AsNoTracking().Where(l => l.SellerId == sellerId && l.IsActive)
            .OrderByDescending(l => l.IsPrimary).ThenBy(l => l.Name)
            .Select(l => new SellerLocationOption(l.LocationId, l.Name, l.City, l.IsPrimary, l.IsActive)).ToListAsync();
        ViewBag.History = await Mine.OrderByDescending(a => a.AnalysisId)
            .Select(a => new SellerAnalysisSummary(a.AnalysisId, a.ProductName, a.Recommendation)).Take(20).ToListAsync();
        return View("Index", form);
    }

    private IActionResult ChoosePlan() => RedirectToAction("Plans", "Seller", new { required = true });

    private static bool IsPlaceholder(string? value) => string.IsNullOrWhiteSpace(value)
        || value.Trim().Equals("short action", StringComparison.OrdinalIgnoreCase)
        || value.Trim().Equals("brief evidence-based explanation", StringComparison.OrdinalIgnoreCase);

    private static string[] NormalizeItems(IEnumerable<string>? values, int maximumCount, int maximumLength) =>
        (values ?? []).Select(value => Limit(value, maximumLength))
            .Where(value => !IsPlaceholder(value))
            .Take(maximumCount)
            .ToArray();

    private static string Limit(string? value, int maximum) => string.IsNullOrWhiteSpace(value)
        ? "" : value.Trim()[..Math.Min(value.Trim().Length, maximum)];
}

