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
    SellerAiContextService aiContext, LocalSellerAiService ai,
    PurchaseAnalysisPdfService purchaseAnalysisPdf, DemandForecastService forecasts,
    BusinessCalendar calendar, ILogger<PurchaseController> logger, PurchaseEvidenceService purchaseEvidence) : StockController
{
    private IQueryable<AdvisorAnalysis> Mine => db.AdvisorAnalyses.AsNoTracking().Where(a => a.Seller.UserId == UserId);
    private IQueryable<SellerLocation> Locations(long sellerId) =>
        db.SellerLocations.AsNoTracking().Where(l => l.SellerId == sellerId && l.IsActive);

    private IQueryable<Product> Substitutes(long sellerId, int categoryId) =>
        db.Products.AsNoTracking().Where(p => p.SellerId == sellerId && p.CategoryId == categoryId
            && p.Status != "archived" && p.ApprovalStatus != "rejected"
            && (p.Sku == null || !p.Sku.StartsWith(SellerBundleStock.SkuPrefix)));

    public async Task<IActionResult> Index(long? analysisId, bool useSuggested = false)
    {
        var sellerId = await SellerSubscriptions.SellerId(db, UserId);
        if (!await SellerSubscriptions.CanUseAi(db, sellerId, environment.IsDevelopment())) return ChoosePlan();
        var store = await db.SellerProfiles.AsNoTracking().SingleAsync(s => s.SellerId == sellerId);
        var storeCategory = await SellerCatalog.ResolveStoreCategoryAsync(db, store.BusinessCategory);
        if (storeCategory is null) return RedirectToAction("StoreProfile", "Seller");

        var form = new PurchaseForm
        {
            CategoryId = storeCategory.CategoryId,
            StoreType = store.StoreType, TargetCustomers = store.TargetCustomers, VisitorsPerDay = store.AverageVisitorsPerDay
        };
        if (analysisId is long id)
        {
            var row = await Mine.SingleOrDefaultAsync(a => a.AnalysisId == id);
            if (row is null) return NotFound();
            if (row.CategoryId is int savedCategoryId && savedCategoryId != storeCategory.CategoryId)
            {
                ModelState.AddModelError("", "This saved analysis is for a different category. Open the original report to review it.");
                return await Show(form, sellerId, storeCategory);
            }

            var scenario = PurchaseScenario.Read(row.AnalysisJson);
            if (scenario is { ProductId: not null } or { Forecast: not null })
            {
                ViewBag.OldStockReport = true;
                return await Show(form, sellerId, storeCategory);
            }

            var evidence = scenario?.FirstPurchase;
            var reviewQuantity = useSuggested ? new PurchaseAnalysisReport(row, scenario).SmallerQuantity : null;
            ViewBag.PrefilledSuggestion = reviewQuantity.HasValue;
            return await Show(new PurchaseForm
            {
                ProductName = row.ProductName, CategoryId = storeCategory.CategoryId, Quantity = reviewQuantity ?? row.PurchaseQuantity ?? 1,
                UnitCost = row.PurchaseUnitCost ?? 0, SellingPrice = row.ExpectedSellingPrice ?? 0,
                StoreType = row.StoreType, TargetCustomers = row.TargetCustomers,
                VisitorsPerDay = row.VisitorsPerDay, Season = scenario?.Season,
                LocationId = scenario?.LocationId,
                MapCoordinates = evidence?.Fit?.MapPoint?.Coordinates,
                TargetSellingSeason = evidence?.Fit?.TargetSeason, NeededBy = evidence?.Fit?.NeededBy,
                SubstituteProductId = evidence?.Fit?.Substitute?.ProductId,
                CustomerAcceptsSubstitute = evidence?.Fit?.CustomerAcceptsSubstitute == true,
                ComparableProduct = evidence?.ComparableProduct, ComparableUnitsSold30Days = evidence?.ComparableUnitsSold30Days,
                ConfirmedCustomerUnits = evidence?.ConfirmedCustomerUnits,
                SupplierLeadTimeDays = scenario?.SupplierLeadTimeDays is > 0 ? scenario.SupplierLeadTimeDays : 14,
                Planning = evidence?.Details?.Inputs ?? new()
            }, sellerId, storeCategory);
        }

        return await Show(form, sellerId, storeCategory, selectOnlyBranch: true);
    }

    [HttpPost, RequestSizeLimit(1_700_000)]
    public async Task<IActionResult> Index(PurchaseForm form, CancellationToken cancellationToken)
    {
        var sellerId = await SellerSubscriptions.SellerId(db, UserId, cancellationToken);
        if (!await SellerSubscriptions.CanUseAi(db, sellerId, environment.IsDevelopment(), cancellationToken)) return ChoosePlan();
        var businessCategory = await db.SellerProfiles.AsNoTracking().Where(s => s.SellerId == sellerId)
            .Select(s => s.BusinessCategory).SingleAsync(cancellationToken);
        var storeCategory = await SellerCatalog.ResolveStoreCategoryAsync(db, businessCategory, cancellationToken);
        if (storeCategory is null) return RedirectToAction("StoreProfile", "Seller");
        form.CategoryId = storeCategory.CategoryId;
        ModelState.Remove(nameof(form.CategoryId));

        if (!string.IsNullOrWhiteSpace(form.ProductName) && form.ProductName.Length <= 200)
        {
            var normalizedName = form.ProductName.Trim().ToUpperInvariant();
            if (await db.Products.AsNoTracking().AnyAsync(p => p.SellerId == sellerId && p.Status != "archived"
                    && p.ProductName.Trim().ToUpper() == normalizedName, cancellationToken))
                ModelState.AddModelError(nameof(form.ProductName), "This product is already in your catalog. Open Demand Forecast to review its sales and stock.");
        }
        if (form.ComparableUnitsSold30Days.HasValue && string.IsNullOrWhiteSpace(form.ComparableProduct))
            ModelState.AddModelError(nameof(form.ComparableProduct), "Enter the name of the comparable product for the sales figure you provided.");
        var today = DateOnly.FromDateTime(calendar.ToLocal(DateTime.UtcNow));
        if (form.NeededBy is DateOnly deadline && deadline < today)
            ModelState.AddModelError(nameof(form.NeededBy), "Choose a selling deadline of today or later.");
        if (form.TargetSellingSeason is PurchaseSeason season && !Enum.IsDefined(season))
            ModelState.AddModelError(nameof(form.TargetSellingSeason), "Choose an available selling season.");
        var branch = form.LocationId is long locationId
            ? await Locations(sellerId).SingleOrDefaultAsync(l => l.LocationId == locationId, cancellationToken)
            : null;
        if (form.LocationId.HasValue && branch is null)
            ModelState.AddModelError(nameof(form.LocationId), "Choose an active selling location for your store.");
        var mapPoint = PurchaseMapPoint.Parse(form.MapCoordinates);
        if (!string.IsNullOrWhiteSpace(form.MapCoordinates))
        {
            if (branch is null)
                ModelState.AddModelError(nameof(form.LocationId), "Select which selling branch this map pin belongs to.");
            if (mapPoint is null)
                ModelState.AddModelError(nameof(form.MapCoordinates), "Enter the latitude and longitude separated by a comma. Use a dot for decimals.");
        }
        if (form.CustomerAcceptsSubstitute && !form.SubstituteProductId.HasValue)
            ModelState.AddModelError(nameof(form.SubstituteProductId), "Choose the equivalent product your customers accept.");
        if (form.Planning.Channel is not (PurchaseChannel.InStore or PurchaseChannel.StockMind))
            ModelState.AddModelError("Planning.Channel", "Choose where you plan to sell the product.");
        if (form.Planning.MinimumOrderQuantity is int minimum && form.Quantity < minimum)
            ModelState.AddModelError(nameof(form.Quantity), "Planned quantity must meet the supplier's minimum order quantity.");
        if (form.Planning.Channel == PurchaseChannel.StockMind)
        {
            if (!form.Planning.DeliveryPerUnit.HasValue)
                ModelState.AddModelError("Planning.DeliveryPerUnit", "Enter the shipping cost you pay per sold unit, or 0 when it is fully covered.");
            if (!form.Planning.DeliveryDays.HasValue)
                ModelState.AddModelError("Planning.DeliveryDays", "Enter the estimated shipping days to your customers, or 0 for pickup.");
        }

        PurchaseSubstitute? substitute = null;
        if (form.SubstituteProductId is long substituteId && ModelState.IsValid)
        {
            var product = await Substitutes(sellerId, form.CategoryId)
                .Where(p => p.ProductId == substituteId)
                .Select(p => new
                {
                    p.ProductId,
                    HasStockRecord = p.LocationInventories.Any(i => i.Location.IsActive && i.Location.SellerId == sellerId
                        && (form.LocationId == null || i.LocationId == form.LocationId))
                        || (form.LocationId == null && !p.LocationInventories.Any(i => i.Location.SellerId == sellerId)
                            && p.Inventory != null)
                }).SingleOrDefaultAsync(cancellationToken);
            var report = product is not null
                ? await forecasts.BuildAsync(sellerId, substituteId, form.LocationId, 30, cancellationToken,
                    excludeSimulatedSales: true)
                : null;
            if (report is null)
                ModelState.AddModelError(nameof(form.SubstituteProductId), "Choose an available alternative from your catalog.");
            else
                substitute = new(report.ProductId, report.ProductName,
                    product!.HasStockRecord ? Math.Max(0, report.Available - report.Reserved) : null,
                    report.HasSalesEvidence ? report.SalesLast30Days : null);
        }
        if (substitute?.FreeUnits is null)
        {
            var stock = await db.ProductLocationInventories.AsNoTracking()
                .Where(i => i.Product.SellerId == sellerId && i.Product.CategoryId == form.CategoryId
                    && i.Product.Status != "archived" && i.Location.IsActive && (form.LocationId == null || i.LocationId == form.LocationId))
                .SumAsync(i => i.AvailableQuantity > i.ReservedQuantity
                    ? (long)i.AvailableQuantity - i.ReservedQuantity : 0L, cancellationToken);
            form.Planning.CurrentStockUnits = (int)Math.Min(1000000, stock);
        }
        var (photo, type) = await SellerAnalysisPhoto.ReadAsync(form.Photo, cancellationToken);
        if (form.Photo is not null && type is null)
            ModelState.AddModelError(nameof(form.Photo), "Choose a JPG, PNG or WEBP image up to 1.5 MB.");
        if (!ModelState.IsValid) return await Show(form, sellerId, storeCategory);

        var store = await aiContext.LoadAsync(sellerId, form.CategoryId, cancellationToken,
            excludeSimulatedSales: true, locationId: branch?.LocationId);
        var location = branch is null ? null : PurchaseLocationOption.From(branch.LocationId, branch.Name,
            branch.IsPrimary, branch.Address, branch.City, branch.Country);
        form.UnitCost = Math.Round(form.UnitCost, 2, MidpointRounding.AwayFromZero);
        form.SellingPrice = Math.Round(form.SellingPrice, 2, MidpointRounding.AwayFromZero);
        form.VisitorsPerDay ??= store.AverageVisitorsPerDay;
        var evidence = await purchaseEvidence.LoadAsync(sellerId, form, substitute,
            branch?.City ?? store.City, branch?.Country ?? store.Country, cancellationToken);
        var assessment = PurchaseDecisionEngine.Evaluate(form, today, location?.Label ?? "Whole store", substitute,
            mapPoint, location?.Address, evidence);
        var checks = assessment.FollowUps();
        var nextSteps = checks.Values.ToArray();
        string? model = null;
        using var rankingTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        rankingTimeout.CancelAfter(TimeSpan.FromSeconds(12));
        try
        {
            nextSteps = await ai.RankPurchaseStepsAsync(assessment.Outcome, checks, rankingTimeout.Token);
            model = ai.Model;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested
            && ex is InvalidOperationException or HttpRequestException or JsonException or OperationCanceledException)
        {
            logger.LogInformation(ex, "Purchase follow-up ranking unavailable. Using the standard order.");
        }

        var scenario = new PurchaseScenario(null, null, null, null, assessment.SuggestedUnits, Model: model)
        {
            NextSteps = nextSteps,
            CategoryUnitsSoldLast90Days = store.CategoryUnitsSoldLast90Days,
            CategoryStockOnHand = store.CategoryStockOnHand,
            StoreVisitorsPerDay = form.VisitorsPerDay ?? store.AverageVisitorsPerDay,
            LocationId = form.LocationId,
            CategoryContextIsLocationScoped = branch is not null,
            SupplierLeadTimeDays = form.SupplierLeadTimeDays,
            FirstPurchase = assessment
        };
        var row = new AdvisorAnalysis
        {
            SellerId = sellerId, ProductName = form.ProductName.Trim(), CategoryId = form.CategoryId,
            PurchaseQuantity = form.Quantity, PurchaseUnitCost = form.UnitCost, ExpectedSellingPrice = form.SellingPrice,
            StoreLocation = branch?.Address, BusinessCategory = store.BusinessCategory,
            StoreType = form.StoreType, TargetCustomers = form.TargetCustomers,
            VisitorsPerDay = form.VisitorsPerDay, Photo = photo, PhotoType = type,
            Recommendation = assessment.Decision,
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
        return View(new PurchaseAnalysisReport(row, PurchaseScenario.Read(row.AnalysisJson)));
    }

    [HttpPost]
    public async Task<IActionResult> RecordOutcome(long id, PurchaseOutcomeForm outcome, CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(calendar.ToLocal(DateTime.UtcNow));
        await using var transaction = await Commerce.Lock(db);
        var row = await db.AdvisorAnalyses.SingleOrDefaultAsync(a => a.AnalysisId == id && a.Seller.UserId == UserId, cancellationToken);
        var scenario = PurchaseScenario.Read(row?.AnalysisJson);
        if (row is null || scenario is not { FirstPurchase.Details: not null }) return NotFound();
        var earliest = DateOnly.FromDateTime(calendar.ToLocal(row.CreatedAt));
        if (!ModelState.IsValid || outcome.BoughtUnits is not int bought || outcome.SoldUnits is not int sold
            || sold > bought || (bought > 0 && (outcome.PurchasedOn is not DateOnly purchased || purchased < earliest || purchased > today))
            || (bought == 0 && outcome.PurchasedOn.HasValue))
        {
            TempData["PurchaseOutcomeMessage"] = "Enter valid quantities and a purchase date between the analysis date and today. Leave the date blank if you did not buy.";
            return RedirectToAction(nameof(Report), new { id });
        }

        row.AnalysisJson = JsonSerializer.Serialize(scenario with { FollowThrough = new PurchaseOutcomeLog(bought, sold, outcome.PurchasedOn, today) });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        TempData["PurchaseOutcomeMessage"] = "Outcome saved.";
        return RedirectToAction(nameof(Report), new { id });
    }

    public async Task<IActionResult> Download(long id)
    {
        var row = await Mine.Include(a => a.Category).Include(a => a.Seller)
            .SingleOrDefaultAsync(a => a.AnalysisId == id);
        if (row is null) return NotFound();
        var scenario = PurchaseScenario.Read(row.AnalysisJson);
        var report = purchaseAnalysisPdf.Create(row, scenario, row.Seller.StoreName);
        Response.Headers.CacheControl = "private, no-store";
        return File(report, "application/pdf", $"stockmind-purchase-analysis-{id}.pdf");
    }

    public async Task<IActionResult> Photo(long id)
    {
        var image = await Mine.Where(a => a.AnalysisId == id).Select(a => new { a.Photo, a.PhotoType }).SingleOrDefaultAsync();
        if (image?.Photo is null || image.PhotoType is null) return NotFound();
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers.CacheControl = "private, no-store";
        return File(image.Photo, image.PhotoType);
    }

    private async Task<IActionResult> Show(PurchaseForm form, long sellerId, Category storeCategory, bool selectOnlyBranch = false)
    {
        ViewBag.FreeTrialsRemaining = await SellerSubscriptions.FreeTrialsRemaining(db, sellerId);
        ViewBag.PremiumActive = await SellerSubscriptions.HasPremium(db, sellerId, DateTime.UtcNow, environment.IsDevelopment());
        ViewBag.StoreCategory = storeCategory.CategoryName;
        var locations = await Locations(sellerId).OrderByDescending(l => l.IsPrimary).ThenBy(l => l.Name)
            .Select(l => new { l.LocationId, l.Name, l.IsPrimary, l.Address, l.City, l.Country }).ToListAsync();
        if (selectOnlyBranch && locations.Count == 1) form.LocationId = locations[0].LocationId;
        ViewBag.Locations = locations.Select(l => PurchaseLocationOption.From(l.LocationId, l.Name, l.IsPrimary,
            l.Address, l.City, l.Country)).ToArray();
        ViewBag.Substitutes = await Substitutes(sellerId, storeCategory.CategoryId).OrderBy(p => p.ProductName)
            .Select(p => new SellerProductOption(p.ProductId, p.ProductName, p.Sku, p.CategoryId, storeCategory.CategoryName))
            .ToListAsync();
        var history = await Mine.OrderByDescending(a => a.AnalysisId)
            .Select(a => new { a.AnalysisId, a.ProductName, a.Recommendation, a.AnalysisJson }).Take(20).ToListAsync();
        ViewBag.History = history.Select(a => new SellerAnalysisSummary(a.AnalysisId, a.ProductName, a.Recommendation,
            PurchaseScenario.Read(a.AnalysisJson)?.FollowThrough?.Status)).ToArray();
        return View("Index", form);
    }

    private IActionResult ChoosePlan() => RedirectToAction("Plans", "Seller", new { required = true });

}

