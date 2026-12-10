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
        CancellationToken cancellationToken = default, bool excludeSimulatedSales = false)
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
        var refreshedAt = DateTime.UtcNow;
        var windowStart = refreshedAt.AddDays(-HistoryDays);
        var salesCandidates = await db.OrderItems.AsNoTracking()
            .Where(i => i.SellerId == sellerId && i.Listing.ProductId == productId
                && i.Order.OrderStatus == "delivered"
                && (i.Order.CreatedAt >= windowStart || i.Order.Shipments.Any(s => s.SellerId == sellerId && s.DeliveredAt >= windowStart)))
            .Select(i => new
            {
                i.FulfilledLocationId,
                DeliveredAt = i.Order.Shipments.Where(s => s.SellerId == sellerId)
                    .Select(s => s.DeliveredAt).FirstOrDefault() ?? i.Order.CreatedAt,
                Units = (long)i.Quantity * (i.UnitsPerLot ?? 1),
                Test = i.Order.GuestEmail == RecommendationDemo.SimulatedSalesEmail || i.Order.Shipments.Any(s =>
                    s.ShipmentEvents.Any(e => e.EventDescription == TestDelivery.Completed))
            }).ToListAsync(cancellationToken);
        salesCandidates.AddRange(await SellerBundleStock.DeliveredComponents(db, sellerId)
            .Where(m => m.Inventory.ProductId == productId
                && (m.ReferenceOrder!.CreatedAt >= windowStart
                    || m.ReferenceOrder.Shipments.Any(s => s.SellerId == sellerId && s.DeliveredAt >= windowStart)))
            .Select(m => new
            {
                FulfilledLocationId = m.LocationId,
                DeliveredAt = m.ReferenceOrder!.Shipments.Where(s => s.SellerId == sellerId)
                    .Select(s => s.DeliveredAt).FirstOrDefault() ?? m.ReferenceOrder.CreatedAt,
                Units = -(long)m.QuantityChange,
                Test = m.ReferenceOrder.GuestEmail == RecommendationDemo.SimulatedSalesEmail || m.ReferenceOrder.Shipments.Any(s =>
                    s.ShipmentEvents.Any(e => e.EventDescription == TestDelivery.Completed))
            }).ToListAsync(cancellationToken));
        // Shipment delivery time is the primary sales date. Older delivered orders without a
        // recorded shipment timestamp fall back to their order date and are labeled below.
        var salesRows = salesCandidates.Where(s => s.DeliveredAt >= windowStart && s.DeliveredAt <= refreshedAt
            && (!excludeSimulatedSales || !s.Test)).ToList();

        var relevantSales = locationId is long location
            ? salesRows.Where(s => s.FulfilledLocationId == location).ToList()
            : salesRows;
        var salesTotal = relevantSales.Count == 0 ? 0L : relevantSales.Sum(s => Math.Max(0, s.Units));
        var hasEvidence = relevantSales.Count > 0 && salesTotal > 0;
        var (low, midpoint, high) = CalculateRange(salesTotal, horizonDays);

        var stockForScope = locationId is long stockLocation
            ? stockByLocation.GetValueOrDefault(stockLocation)
            : null;
        var activeLocationIds = locations.Where(location => location.IsActive).Select(location => location.LocationId).ToHashSet();
        var activeStock = stockRows.Where(row => activeLocationIds.Contains(row.LocationId)).ToList();
        var available = locationId is not null
            ? stockForScope?.AvailableQuantity ?? 0
            : stockRows.Count > 0 ? activeStock.Sum(s => s.AvailableQuantity) : product.Available;
        var reserved = locationId is not null
            ? stockForScope?.ReservedQuantity ?? 0
            : stockRows.Count > 0 ? activeStock.Sum(s => s.ReservedQuantity) : product.Reserved;
        var incoming = locationId is not null
            ? stockForScope?.IncomingQuantity ?? 0
            : activeStock.Sum(s => s.IncomingQuantity);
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

        const int historyBuckets = 5;
        var bucketDays = HistoryDays / historyBuckets;
        var history = Enumerable.Range(0, historyBuckets).Select(index =>
        {
            var start = windowStart.AddDays(index * bucketDays);
            var end = index == historyBuckets - 1 ? refreshedAt : start.AddDays(bucketDays);
            var units = relevantSales.Where(s => s.DeliveredAt >= start
                    && (index == historyBuckets - 1 ? s.DeliveredAt <= end : s.DeliveredAt < end))
                .Sum(s => Math.Max(0, s.Units));
            return new DemandForecastHistoryPoint(start, end, start.ToString("dd MMM"),
                (int)Math.Min(int.MaxValue, units));
        }).ToList();

        return new DemandForecastReport(product.ProductId, product.ProductName, product.Sku,
            product.CategoryName, horizonDays, locationId, scopeName, windowStart,
            refreshedAt, Math.Max(0, available), Math.Max(0, reserved), Math.Max(0, incoming),
            relevantSales.Count == 0 ? 0 : (int)Math.Min(int.MaxValue, salesTotal),
            low, midpoint, high, hasEvidence, evidence,
            "Seller shipment DeliveredAt when recorded; otherwise the legacy order CreatedAt timestamp.",
            byLocation, history) { IncludesTestDeliveries = relevantSales.Any(s => s.Test) };
    }

    public static (int? Low, int? Midpoint, int? High) CalculateRange(long? deliveredUnits, int horizonDays)
    {
        if (deliveredUnits is not > 0) return (null, null, null);
        var midpoint = Scale(deliveredUnits.Value, horizonDays);
        return ((int)Math.Floor(midpoint * 0.8m), midpoint, (int)Math.Ceiling(midpoint * 1.2m));
    }

    private static int Scale(long units, int days)
    {
        var value = Math.Round(units * (decimal)days / HistoryDays, MidpointRounding.AwayFromZero);
        return (int)Math.Clamp(value, 0, 1_000_000);
    }
}
