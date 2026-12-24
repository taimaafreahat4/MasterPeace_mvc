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
    private bool Arabic => Request.Cookies["stockMindLanguage"] == "ar";
    private string T(string english, string arabic) => Arabic ? arabic : english;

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
            VisitorsPerDay = store.AverageVisitorsPerDay
        };
        if (analysisId is long id)
        {
            var row = await Mine.SingleOrDefaultAsync(a => a.AnalysisId == id);
            if (row is null) return NotFound();
            if (row.CategoryId is int savedCategoryId && savedCategoryId != storeCategory.CategoryId)
            {
                var savedCategory = await db.Categories.AsNoTracking().SingleOrDefaultAsync(c => c.CategoryId == savedCategoryId && c.IsActive);
                if (savedCategory is null)
                {
                    ModelState.AddModelError("", T("The saved category is no longer available.", "فئة التقرير المحفوظ لم تعد متاحة."));
                    return await Show(form, sellerId, storeCategory);
                }
                storeCategory = savedCategory;
            }

            var scenario = PurchaseScenario.Read(row.AnalysisJson);
            if (scenario is { ProductId: not null } or { Forecast: not null })
            {
                ViewBag.OldStockReport = true;
                return await Show(form, sellerId, storeCategory);
            }

            var evidence = scenario?.FirstPurchase;
            var savedReport = new PurchaseAnalysisReport(row, scenario);
            var reviewQuantity = useSuggested ? savedReport.SmallerQuantity : null;
            ViewBag.PrefilledSuggestion = reviewQuantity.HasValue;
            return await Show(new PurchaseForm
            {
                ProductName = row.ProductName, CategoryId = storeCategory.CategoryId, Quantity = reviewQuantity ?? row.PurchaseQuantity ?? 1,
                UnitCost = savedReport.Cost ?? 0, SellingPrice = savedReport.Price ?? 0,
                VisitorsPerDay = row.VisitorsPerDay,
                LocationId = scenario?.LocationId,
                MapCoordinates = evidence?.Fit?.MapPoint?.Coordinates,
                TargetSellingSeason = evidence?.Fit?.TargetSeason, NeededBy = evidence?.Fit?.NeededBy,
                SubstituteProductId = evidence?.Fit?.Substitute?.ProductId,
                ComparableProduct = evidence?.ComparableProduct, ComparableUnitsSold30Days = evidence?.ComparableUnitsSold30Days,
                ConfirmedCustomerUnits = reviewQuantity is int reduced && evidence?.ConfirmedCustomerUnits is int requested
                    ? Math.Min(reduced, requested) : evidence?.ConfirmedCustomerUnits,
                SupplierLeadTimeDays = evidence?.Details?.Snapshot is not null || scenario?.SupplierLeadTimeDays is > 0 ? scenario!.SupplierLeadTimeDays : 14,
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
        var defaultCategory = await SellerCatalog.ResolveStoreCategoryAsync(db, businessCategory, cancellationToken);
        if (defaultCategory is null) return RedirectToAction("StoreProfile", "Seller");
        var chosenCategory = await db.Categories.AsNoTracking().SingleOrDefaultAsync(c => c.CategoryId == form.CategoryId && c.IsActive, cancellationToken);
        if (chosenCategory is null)
            ModelState.AddModelError(nameof(form.CategoryId), T("Choose an available category.", "اختاري فئة متاحة."));
        var storeCategory = chosenCategory ?? defaultCategory;

        if (!string.IsNullOrWhiteSpace(form.ProductName) && form.ProductName.Length <= 200)
        {
            var normalizedName = form.ProductName.Trim().ToUpperInvariant();
            if (await db.Products.AsNoTracking().AnyAsync(p => p.SellerId == sellerId && p.Status != "archived"
                    && p.ProductName.Trim().ToUpper() == normalizedName, cancellationToken))
                ModelState.AddModelError(nameof(form.ProductName), "This product is already in your catalog. Open Demand Forecast to review its sales and stock.");
        }
        var today = DateOnly.FromDateTime(calendar.ToLocal(DateTime.UtcNow));
        foreach (var error in PurchaseQuoteValidation.Check(form, today))
            ModelState.AddModelError(error.Field, T(error.English, error.Arabic));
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
        if (form.Planning.Channel is not (PurchaseChannel.InStore or PurchaseChannel.StockMind))
            ModelState.AddModelError("Planning.Channel", "Choose where you plan to sell the product.");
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
                .Select(p => p.ProductId).SingleOrDefaultAsync(cancellationToken);
            var report = product != 0
                ? await forecasts.BuildAsync(sellerId, substituteId, form.LocationId, 30, cancellationToken,
                    excludeSimulatedSales: true)
                : null;
            if (report is null)
                ModelState.AddModelError(nameof(form.SubstituteProductId), "Choose an available alternative from your catalog.");
            else
                substitute = new(report.ProductId, report.ProductName,
                    report.HasSalesEvidence ? report.SalesLast30Days : null);
        }
        var (photo, type) = await SellerAnalysisPhoto.ReadAsync(form.Photo, cancellationToken);
        if (form.Photo is not null && type is null)
            ModelState.AddModelError(nameof(form.Photo), "Choose a JPG, PNG or WEBP image up to 1.5 MB.");
        if (!ModelState.IsValid) return await Show(form, sellerId, storeCategory);

        var store = await aiContext.LoadAsync(sellerId, form.CategoryId, cancellationToken,
            excludeSimulatedSales: true, locationId: branch?.LocationId);
        var location = branch is null ? null : PurchaseLocationOption.From(branch.LocationId, branch.Name,
            branch.IsPrimary, branch.Address, branch.City, branch.Country);
        form.VisitorsPerDay ??= store.AverageVisitorsPerDay;
        var evidence = await purchaseEvidence.LoadAsync(sellerId, form, substitute,
            branch?.City ?? store.City, branch?.Country ?? store.Country, cancellationToken);
        var assessment = PurchaseDecisionEngine.Evaluate(form, today, location?.Label ?? "Whole store", substitute,
            mapPoint, location?.Address, evidence);
        using var explanationTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        explanationTimeout.CancelAfter(TimeSpan.FromSeconds(8));
        try
        {
            var explanation = await ai.ParaphrasePurchaseAsync(PurchasePresentation.Reason(assessment, false),
                PurchasePresentation.Reason(assessment, true), explanationTimeout.Token);
            if (explanation is { } copy && assessment.Details is { Snapshot: { } snapshot } details)
                assessment = assessment with { Details = details with
                    { Snapshot = snapshot with { ExplanationEnglish = copy.English, ExplanationArabic = copy.Arabic } } };
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested
            && ex is InvalidOperationException or HttpRequestException or JsonException or OperationCanceledException)
        {
            logger.LogInformation(ex, "Purchase explanation unavailable. The deterministic report is available.");
        }

        var scenario = new PurchaseScenario(null, null, null, null, assessment.SuggestedUnits)
        {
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
            VisitorsPerDay = form.VisitorsPerDay, Photo = photo, PhotoType = type,
            Recommendation = PurchasePresentation.Title(assessment.Details!.Snapshot!.Verdict, false),
            AnalysisJson = JsonSerializer.Serialize(scenario)
        };
        try
        {
            await using var transaction = await Commerce.Lock(db);
            if (!await SellerSubscriptions.ConsumeAiTrial(db, sellerId, environment.IsDevelopment(), cancellationToken))
                return ChoosePlan();
            db.AdvisorAnalyses.Add(row);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException ex)
        {
            logger.LogError(ex, "Could not save the purchase analysis for seller {SellerId}.", sellerId);
            db.ChangeTracker.Clear();
            ModelState.AddModelError("", T("We couldn't save the report. Your inputs are still here. Select the photo again if needed and retry.",
                "تعذّر حفظ التقرير. مدخلاتك ما زالت موجودة. أعيدي اختيار الصورة إذا لزم الأمر وحاولي مرة ثانية."));
            return await Show(form, sellerId, storeCategory);
        }
        return RedirectToAction(nameof(Report), new { id = row.AnalysisId });
    }

    [HttpPost, RequestSizeLimit(32_000)]
    public IActionResult PreviewQuote(PurchaseQuoteInput quote)
    {
        var relevant = new[] { nameof(quote.Quantity), nameof(quote.UnitCost), nameof(quote.SellingPrice),
            "Planning.Channel", "Planning.InboundTotal", "Planning.CustomsTotal", "Planning.TaxesTotal",
            "Planning.PackagingTotal", "Planning.ReturnRatePercent", "Planning.QuantityDiscountPercent",
            "Planning.DeliveryPerUnit" };
        var invalid = relevant.Any(key => ModelState.TryGetValue(key, out var entry) && entry.Errors.Count > 0);
        if (invalid || !PurchaseQuoteCalculator.CanPreview(quote)) return Json(null);
        var totals = PurchaseQuoteCalculator.Calculate(quote);
        return Json(new
        {
            investment = PurchasePresentation.Money(totals.Economics.UpfrontOrderCost, Arabic),
            breakeven = totals.BreakEven is decimal units ? PurchasePresentation.Number(units) : T("Cannot recover cost", "لا يمكن استرداد التكلفة"),
            profit = PurchasePresentation.Money(totals.FullProfit, Arabic),
            margin = PurchasePresentation.Percent(totals.Economics.MarginPercent),
            priceWarning = quote.SellingPrice <= totals.Economics.LandedUnitCost
        });
    }

    [HttpGet]
    public async Task<IActionResult> Alternatives(int categoryId, CancellationToken cancellationToken)
    {
        var sellerId = await SellerSubscriptions.SellerId(db, UserId, cancellationToken);
        var items = await Substitutes(sellerId, categoryId).OrderBy(p => p.ProductName)
            .Select(p => new { id = p.ProductId, name = p.ProductName }).ToListAsync(cancellationToken);
        return Json(items);
    }

    public async Task<IActionResult> Report(long id)
    {
        var row = await Mine.Include(a => a.Category).SingleOrDefaultAsync(a => a.AnalysisId == id);
        if (row is null) return NotFound();
        var report = new PurchaseAnalysisReport(row, PurchaseScenario.Read(row.AnalysisJson));
        ViewBag.OutcomeToday = DateOnly.FromDateTime(calendar.ToLocal(DateTime.UtcNow))
            .ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        return View(report.Snapshot is null ? "Report" : "QuoteReport", report);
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
            TempData["PurchaseOutcomeMessage"] = T("Enter valid quantities and a purchase date between the analysis date and today. Leave the date blank if you did not buy.",
                "أدخلي كميات صحيحة وتاريخ شراء بين يوم التحليل واليوم. اتركي التاريخ فارغًا إذا لم تشتري.");
            return RedirectToAction(nameof(Report), new { id });
        }

        row.AnalysisJson = JsonSerializer.Serialize(scenario with { FollowThrough = new PurchaseOutcomeLog(bought, sold, outcome.PurchasedOn, today) });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        TempData["PurchaseOutcomeMessage"] = T("Outcome saved.", "تم حفظ النتيجة.");
        return RedirectToAction(nameof(Report), new { id });
    }

    public async Task<IActionResult> Download(long id)
    {
        var row = await Mine.Include(a => a.Category).Include(a => a.Seller)
            .SingleOrDefaultAsync(a => a.AnalysisId == id);
        if (row is null) return NotFound();
        var scenario = PurchaseScenario.Read(row.AnalysisJson);
        var report = purchaseAnalysisPdf.Create(row, scenario, row.Seller.StoreName, Arabic);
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
        ViewBag.Categories = await db.Categories.AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.CategoryName).ToListAsync();
        ViewBag.Today = DateOnly.FromDateTime(calendar.ToLocal(DateTime.UtcNow)).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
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

