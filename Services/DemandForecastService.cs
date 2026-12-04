using Microsoft.EntityFrameworkCore;
using StockMind.Data;
using StockMind.Models;

namespace StockMind.Services;

/// <summary>
/// Shared, explainable demand calculation for the forecast page and saved AI reports.
/// A scenario range is a planning range around the 30-day run rate, never a confidence interval.
/// </summary>
public sealed class DemandForecastService(StockMindDb db)
{
    private const int HistoryDays = 30;

    public async Task<DemandForecastReport?> BuildAsync(
        long sellerId, long productId, long? locationId, int horizonDays,
        CancellationToken cancellationToken = default)
    {
        if (horizonDays is not (7 or 30 or 60 or 90)) return null;
        var product = await db.Products.AsNoTracking()
            .Where(p => p.ProductId == productId && p.SellerId == sellerId && p.Status != "archived")
            .Select(p => new
            {
                p.ProductId, p.ProductName, p.Sku, p.CreatedAt, p.Category.CategoryName,
                Available = p.Inventory == null ? 0 : p.Inventory.AvailableQuantity,
                Reserved = p.Inventory == null ? 0 : p.Inventory.ReservedQuantity
            }).SingleOrDefaultAsync(cancellationToken);
        if (product is null) return null;

        var locations = await db.SellerLocations.AsNoTracking()
            .Where(l => l.SellerId == sellerId)
            .OrderByDescending(l => l.IsPrimary).ThenBy(l => l.Name)
            .Select(l => new { l.LocationId, l.Name, l.City, l.IsPrimary, l.IsActive })
            .ToListAsync(cancellationToken);
        if (locationId is long selected && !locations.Any(l => l.LocationId == selected && l.IsActive)) return null;

        var stockRows = await db.ProductLocationInventories.AsNoTracking()
            .Where(i => i.ProductId == productId && i.Location.SellerId == sellerId)
            .Select(i => new { i.LocationId, i.Location.Name, i.AvailableQuantity, i.ReservedQuantity, i.IncomingQuantity })
            .ToListAsync(cancellationToken);
        var stockByLocation = stockRows.ToDictionary(i => i.LocationId);
        var windowStart = DateTime.UtcNow.AddDays(-HistoryDays);
        var salesRows = await db.OrderItems.AsNoTracking()
            .Where(i => i.SellerId == sellerId && i.Listing.ProductId == productId
                && i.Order.OrderStatus == "delivered" && i.Order.CreatedAt >= windowStart)
            .Select(i => new
            {
                i.FulfilledLocationId,
                Units = (long)i.Quantity * (i.UnitsPerLot ?? 1)
            }).ToListAsync(cancellationToken);

        var relevantSales = locationId is long location
            ? salesRows.Where(s => s.FulfilledLocationId == location).ToList()
            : salesRows;
        var salesTotal = relevantSales.Count == 0 ? 0L : relevantSales.Sum(s => Math.Max(0, s.Units));
        var hasEvidence = relevantSales.Count > 0 && salesTotal > 0;
        int? midpoint = hasEvidence ? Scale(salesTotal, horizonDays) : null;
        int? low = midpoint is int mid ? (int)Math.Floor(mid * 0.8d) : null;
        int? high = midpoint is int center ? (int)Math.Ceiling(center * 1.2d) : null;

        var stockForScope = locationId is long stockLocation
            ? stockByLocation.GetValueOrDefault(stockLocation)
            : null;
        var available = locationId is not null
            ? stockForScope?.AvailableQuantity ?? 0
            : stockRows.Count > 0 ? stockRows.Sum(s => s.AvailableQuantity) : product.Available;
        var reserved = locationId is not null
            ? stockForScope?.ReservedQuantity ?? 0
            : stockRows.Count > 0 ? stockRows.Sum(s => s.ReservedQuantity) : product.Reserved;
        var incoming = locationId is not null
            ? stockForScope?.IncomingQuantity ?? 0
            : stockRows.Sum(s => s.IncomingQuantity);
        var selectedLocationName = locations.FirstOrDefault(l => l.LocationId == locationId)?.Name;
        var scopeName = locationId is null ? "All locations" : selectedLocationName ?? "Selected location";
        var evidence = hasEvidence
            ? $"Delivered Stock Mind orders · last {HistoryDays} days · {salesTotal:N0} units. The scenario range is ±20% of the observed run rate and is not a confidence interval."
            : locationId is not null && salesRows.Any(s => s.FulfilledLocationId is null)
                ? "No delivered sales are mapped to this location. Older or unassigned sales remain unknown and are not attributed to this location."
                : product.CreatedAt > windowStart
                    ? "No delivered sales were recorded during the product's available history. This is not proof of zero market demand."
                    : "No delivered sales were recorded in the last 30 days. This is not a confirmed zero-demand forecast.";

        var byLocation = locations.Select(location =>
        {
            var ownSales = salesRows.Where(s => s.FulfilledLocationId == location.LocationId).ToList();
            var hasLocationEvidence = ownSales.Count > 0 && ownSales.Sum(s => Math.Max(0, s.Units)) > 0;
            var locationMid = hasLocationEvidence
                ? Scale(ownSales.Sum(s => Math.Max(0, s.Units)), horizonDays)
                : (int?)null;
            var inventory = stockByLocation.GetValueOrDefault(location.LocationId);
            var salesStatus = hasLocationEvidence
                ? location.IsActive ? "Delivered sales mapped to this location" : "Inactive location · delivered sales mapped here"
                : salesRows.Any(s => s.FulfilledLocationId is null)
                    ? "No mapped sales; historical location unknown"
                    : "No delivered sales recorded";
            return new DemandForecastStockRow(location.LocationId, location.Name,
                inventory?.AvailableQuantity ?? 0, inventory?.ReservedQuantity ?? 0,
                inventory?.IncomingQuantity ?? 0,
                hasLocationEvidence ? (int)Math.Min(int.MaxValue, ownSales.Sum(s => Math.Max(0, s.Units))) : null,
                locationMid, salesStatus);
        }).ToList();
        var unassignedUnits = salesRows.Where(s => s.FulfilledLocationId is null).Sum(s => Math.Max(0, s.Units));
        if (salesRows.Any(s => s.FulfilledLocationId is null))
            byLocation.Add(new DemandForecastStockRow(null, "Location unknown", 0, 0, 0,
                (int)Math.Min(int.MaxValue, unassignedUnits), null,
                "Delivered sales exist, but their fulfillment location was not recorded."));

        return new DemandForecastReport(product.ProductId, product.ProductName, product.Sku,
            product.CategoryName, horizonDays, locationId, scopeName, windowStart,
            DateTime.UtcNow, Math.Max(0, available), Math.Max(0, reserved), Math.Max(0, incoming),
            relevantSales.Count == 0 ? 0 : (int)Math.Min(int.MaxValue, salesTotal),
            low, midpoint, high, hasEvidence, evidence, byLocation);
    }

    private static int Scale(long units, int days)
    {
        var value = Math.Round(units * days / (double)HistoryDays, MidpointRounding.AwayFromZero);
        return (int)Math.Clamp(value, 0, 1_000_000);
    }
}
