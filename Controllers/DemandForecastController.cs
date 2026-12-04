using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StockMind.Data;
using StockMind.Models;
using StockMind.Services;

namespace StockMind.Controllers;

[Authorize(Roles = "seller")]
public sealed class DemandForecastController(StockMindDb db, DemandForecastService forecast) : StockController
{
    [HttpGet]
    public async Task<IActionResult> Index(long? productId, long? locationId, int horizonDays = 30,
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
            report = await forecast.BuildAsync(sellerId, selectedProduct, locationId, horizonDays, cancellationToken);
            if (report is null && !products.Any(p => p.ProductId == selectedProduct)) return NotFound();
            if (report is null && locationId is not null) return NotFound();
        }
        return View(new DemandForecastPageModel(products, locations, productId, locationId, horizonDays, report));
    }

    [HttpGet]
    public async Task<IActionResult> Download(long productId, long? locationId, int horizonDays = 30,
        CancellationToken cancellationToken = default)
    {
        var sellerId = await SellerSubscriptions.SellerId(db, UserId, cancellationToken);
        var report = await forecast.BuildAsync(sellerId, productId, locationId, horizonDays, cancellationToken);
        if (report is null) return NotFound();
        var lines = new List<string>
        {
            "Stock Mind demand forecast",
            $"Product: {report.ProductName} ({report.Sku ?? "No SKU"})",
            $"Scope: {report.ScopeName}",
            $"Horizon: {report.HorizonDays} days",
            $"Historical window: {report.WindowStartUtc:O} to {report.RefreshedAtUtc:O}",
            $"Available: {report.Available}; reserved: {report.Reserved}; incoming: {report.Incoming}",
            $"Delivered units in the last 30 days: {report.SalesLast30Days?.ToString() ?? "Unavailable"}",
            $"Scenario range: {report.ForecastLow?.ToString() ?? "Unavailable"}–{report.ForecastHigh?.ToString() ?? "Unavailable"}",
            $"Forecast midpoint: {report.ForecastMidpoint?.ToString() ?? "Insufficient evidence"}",
            report.EvidenceMessage,
            "Range is a planning scenario based on the 30-day delivered-sales run rate (±20%); it is not a confidence interval."
        };
        lines.Add("Location,Available,Reserved,Incoming,DeliveredSales30d,ForecastMidpoint,SalesStatus");
        lines.AddRange(report.Locations.Select(l => string.Join(',',
            Csv(l.LocationName), l.Available, l.Reserved, l.Incoming,
            l.SalesLast30Days?.ToString() ?? "", l.ForecastMidpoint?.ToString() ?? "", Csv(l.SalesStatus))));
        return File(Encoding.UTF8.GetBytes(string.Join(Environment.NewLine, lines)), "text/csv; charset=utf-8",
            $"stockmind-forecast-{productId}-{horizonDays}d.csv");
    }

    private static string Csv(string value) => $"\"{value.Replace("\"", "\"\"")}\"";
}
