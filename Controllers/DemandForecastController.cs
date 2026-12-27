using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StockMind.Data;
using StockMind.Models;
using StockMind.Services;

namespace StockMind.Controllers;

[Authorize(Roles = "seller")]
public sealed class DemandForecastController(StockMindDb db, DemandForecastService forecast,
    SellerAiContextService aiContext, LocalSellerAiService ai, DemandForecastPdfService pdf,
    IWebHostEnvironment environment) : StockController
{
    [HttpGet]
    public async Task<IActionResult> Index(long? productId, long? locationId, int horizonDays = 30,
        bool manualFactors = false, bool useTrend = false, bool useWeekday = false, bool useSeasonality = false,
        CancellationToken cancellationToken = default)
    {
        var sellerId = await SellerSubscriptions.SellerId(db, UserId, cancellationToken);
        var products = await db.Products.AsNoTracking()
            .Where(p => p.SellerId == sellerId && p.Status != "archived")
            .OrderBy(p => p.ProductName)
            .Select(p => new SellerProductOption(p.ProductId, p.ProductName, p.Sku, p.CategoryId, p.Category.CategoryName))
            .ToListAsync(cancellationToken);
        var locations = await db.SellerLocations.AsNoTracking()
            .Where(l => l.SellerId == sellerId && l.IsActive)
            .OrderByDescending(l => l.IsPrimary).ThenBy(l => l.Name)
            .Select(l => new SellerLocationOption(l.LocationId, l.Name, l.City, l.IsPrimary, l.IsActive))
            .ToListAsync(cancellationToken);
        horizonDays = horizonDays is 7 or 30 or 60 or 90 ? horizonDays : 30;
        if (productId is null) productId = products.FirstOrDefault()?.ProductId;

        DemandForecastReport? report = null;
        if (productId is long selectedProduct)
        {
            var factors = manualFactors ? new ForecastFactorSelection(useTrend, useWeekday, useSeasonality) : null;
            report = await forecast.BuildAsync(sellerId, selectedProduct, locationId, horizonDays,
                cancellationToken, factors: factors);
            if (report is null && !products.Any(p => p.ProductId == selectedProduct)) return NotFound();
            if (report is null && locationId is not null) return NotFound();
        }
        var sellerCanUseAi = await SellerSubscriptions.CanUseAi(db, sellerId, environment.IsDevelopment(), cancellationToken);
        ViewBag.AiReportAvailable = sellerCanUseAi;
        return View(new DemandForecastPageModel(products, locations, productId, locationId, horizonDays, report));
    }

    [HttpPost]
    public async Task<IActionResult> Download(long productId, long? locationId, int horizonDays = 30,
        bool includeAi = true, bool manualFactors = false, bool useTrend = false,
        bool useWeekday = false, bool useSeasonality = false, CancellationToken cancellationToken = default)
    {
        var sellerId = await SellerSubscriptions.SellerId(db, UserId, cancellationToken);
        var factors = manualFactors ? new ForecastFactorSelection(useTrend, useWeekday, useSeasonality) : null;
        var report = await forecast.BuildAsync(sellerId, productId, locationId, horizonDays,
            cancellationToken, factors: factors);
        if (report is null) return NotFound();
        var store = await db.SellerProfiles.AsNoTracking().Where(s => s.SellerId == sellerId)
            .Select(s => new { s.StoreName }).SingleAsync(cancellationToken);
        DemandForecastAiInsight? insight = null;
        var canUseAi = includeAi && await SellerSubscriptions.CanUseAi(db, sellerId, environment.IsDevelopment(), cancellationToken);
        var aiStatus = includeAi ? "AI runs are currently unavailable for this account." : "";
        if (canUseAi)
        {
            try
            {
                var categoryId = await db.Products.AsNoTracking().Where(p => p.ProductId == productId && p.SellerId == sellerId)
                    .Select(p => p.CategoryId).SingleAsync(cancellationToken);
                var storeContext = await aiContext.LoadAsync(sellerId, categoryId, cancellationToken);
                var generated = await ai.AnalyzeForecastAsync(storeContext, report, cancellationToken);
                insight = CleanInsight(generated);
                if (!report.HasSalesEvidence)
                    insight = insight with { Confidence = "Limited" };
                aiStatus = "Local AI insight generated successfully.";
            }
            catch (InvalidOperationException ex)
            {
                aiStatus = $"Local AI was not available: {Short(ex.Message)} No AI run was used; all database figures are included.";
            }
            catch (HttpRequestException)
            {
                aiStatus = "Could not connect to the local Ollama service. No AI run was used; all database figures are included.";
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                aiStatus = "The local Ollama model did not respond in time. No AI run was used; all database figures are included.";
            }
        }

        var bytes = pdf.Create(report, store.StoreName, insight, aiStatus, ai.Model);
        if (insight is not null)
        {
            try
            {
                await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
                if (await SellerSubscriptions.ConsumeAiTrial(db, sellerId, environment.IsDevelopment(), cancellationToken))
                {
                    await db.SaveChangesAsync(cancellationToken);
                    await transaction.CommitAsync(cancellationToken);
                }
                else
                {
                    await transaction.RollbackAsync(cancellationToken);
                    insight = null;
                    aiStatus = "The available free AI runs were used by another report before this PDF was generated. The database forecast is included.";
                    bytes = pdf.Create(report, store.StoreName, insight, aiStatus, ai.Model);
                }
            }
            catch (Exception ex) when (ex is DbUpdateException or CommerceBusyException
                || ex is Microsoft.Data.SqlClient.SqlException { Number: -2 or 1205 or 1222 })
            {
                db.ChangeTracker.Clear();
                insight = null;
                aiStatus = "The AI run could not be recorded. The calculated forecast and database figures are included without an AI explanation.";
                bytes = pdf.Create(report, store.StoreName, null, aiStatus, ai.Model);
            }
        }

        Response.Headers.CacheControl = "private, no-store";
        return File(bytes, "application/pdf", $"stockmind-forecast-{productId}-{horizonDays}d.pdf");
    }

    private static DemandForecastAiInsight CleanInsight(DemandForecastAiInsight result)
    {
        var fields = new[] { result.ExecutiveSummary, result.SalesInterpretation, result.InventoryAdvice, result.DataLimitations };
        if (fields.Any(string.IsNullOrWhiteSpace))
            throw new InvalidOperationException("Ollama returned an incomplete forecast interpretation.");
        var actions = (result.KeyActions ?? []).Where(a => !string.IsNullOrWhiteSpace(a)).Take(3).ToList();
        if (fields.Concat(actions).Any(value => value!.Any(char.IsDigit)))
            throw new InvalidOperationException("Ollama returned unverified numbers in its forecast interpretation.");
        return new DemandForecastAiInsight(
            Short(result.ExecutiveSummary, 420), Short(result.SalesInterpretation, 650),
            Short(result.InventoryAdvice, 650), actions.Select(a => Short(a, 220)).ToList(),
            Short(result.DataLimitations, 500),
            result.Confidence is "High" or "Moderate" or "Limited" ? result.Confidence : "Limited");
    }

    private static string Short(string? value, int max = 260) => string.IsNullOrWhiteSpace(value)
        ? "No explanation was returned by the local model." : value.Trim()[..Math.Min(value.Trim().Length, max)];
}
