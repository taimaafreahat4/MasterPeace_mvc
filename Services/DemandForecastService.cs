using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using StockMind.Data;
using StockMind.Models;

namespace StockMind.Services;

/// <summary>
/// Shared, explainable demand calculation for the forecast page and saved AI reports.
/// Uses local-calendar delivered sales with transparent statistical components.
/// </summary>
public sealed class DemandForecastService(StockMindDb db, BusinessCalendar calendar, IOptions<DemandForecastOptions> settings)
{
    private const int HistoryDays = 30;

    public async Task<DemandForecastReport?> BuildAsync(
        long sellerId, long productId, long? locationId, int horizonDays,
        CancellationToken cancellationToken = default, bool excludeSimulatedSales = false,
        ForecastFactorSelection? factors = null)
    {
        if (horizonDays is not (7 or 30 or 60 or 90)) return null;
        var product = await db.Products.AsNoTracking()
            .Where(p => p.ProductId == productId && p.SellerId == sellerId && p.Status != "archived")
            .Select(p => new
            {
                p.ProductId, p.ProductName, p.Sku, p.CreatedAt, p.CategoryId, p.Category.CategoryName,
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
        var localToday = DateOnly.FromDateTime(calendar.ToLocal(refreshedAt));
        var localHistoryStart = DateOnly.FromDateTime(calendar.ToLocal(product.CreatedAt));
        var seriesStart = localToday.AddDays(-Math.Max(28, settings.Value.HistoryDays));
        if (localHistoryStart > seriesStart) seriesStart = localHistoryStart;
        var windowStart = calendar.ToUtc(seriesStart.ToDateTime(TimeOnly.MinValue));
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
        var dailyTotals = relevantSales.GroupBy(s => DateOnly.FromDateTime(calendar.ToLocal(s.DeliveredAt)))
            .ToDictionary(g => g.Key, g => (int)Math.Min(int.MaxValue, g.Sum(s => Math.Max(0,s.Units))));
        var activeLocationIds = locations.Where(location => location.IsActive).Select(location => location.LocationId).ToHashSet();
        var movementRows = await db.InventoryMovements.AsNoTracking()
            .Where(m => m.Inventory.ProductId == productId && m.CreatedAt >= windowStart && m.CreatedAt <= refreshedAt
                && (locationId.HasValue
                    ? m.LocationId == locationId.Value
                    : m.LocationId != null && activeLocationIds.Contains(m.LocationId.Value)))
            .Select(m => new { m.LocationId, m.CreatedAt, m.QuantityChange })
            .OrderBy(m => m.CreatedAt).ToListAsync(cancellationToken);
        var hasEarlierMovements = await db.InventoryMovements.AsNoTracking()
            .AnyAsync(m => m.Inventory.ProductId == productId && m.CreatedAt < windowStart
                && (locationId.HasValue
                    ? m.LocationId == locationId.Value
                    : m.LocationId != null && activeLocationIds.Contains(m.LocationId.Value)), cancellationToken);
        var movementStart = hasEarlierMovements ? seriesStart
            : movementRows.Count == 0 ? (DateOnly?)null
            : DateOnly.FromDateTime(calendar.ToLocal(movementRows[0].CreatedAt));
        var daily = Enumerable.Range(0,Math.Max(0,localToday.DayNumber-seriesStart.DayNumber))
            .Select(offset =>
            {
                var day = seriesStart.AddDays(offset);
                bool? inStock = null;
                if (movementStart is DateOnly firstMovement && day >= firstMovement)
                {
                    var startOfDay = calendar.ToUtc(day.ToDateTime(TimeOnly.MinValue));
                    var laterChanges = movementRows.Where(m => m.CreatedAt >= startOfDay).Sum(m => (long)m.QuantityChange);
                    var historicalAvailable = locationId is long selectedLocation
                        ? (long)(stockByLocation.GetValueOrDefault(selectedLocation)?.AvailableQuantity ?? 0) - laterChanges
                        : (stockRows.Count > 0
                            ? stockRows.Where(stock => activeLocationIds.Contains(stock.LocationId)).Sum(s => (long)s.AvailableQuantity)
                            : product.Available) - laterChanges;
                    inStock = historicalAvailable > 0;
                }
                return new ForecastDailyObservation(day, dailyTotals.GetValueOrDefault(day), inStock);
            }).ToArray();
        var statistics = DemandForecastMath.Calculate(daily,localToday,settings.Value,factors);
        var similarEstimate = false;
        if (statistics is null)
        {
            var similarProductIds = await db.Products.AsNoTracking()
                .Where(p => p.SellerId == sellerId && p.CategoryId == product.CategoryId
                    && p.ProductId != productId && p.Status != "archived")
                .Select(p => p.ProductId).ToListAsync(cancellationToken);
            if (similarProductIds.Count > 0)
            {
                var similarStartDay = localToday.AddDays(-Math.Max(28, settings.Value.HistoryDays));
                var similarStartUtc = calendar.ToUtc(similarStartDay.ToDateTime(TimeOnly.MinValue));
                var similarRows = await db.OrderItems.AsNoTracking()
                    .Where(i => i.SellerId == sellerId && similarProductIds.Contains(i.Listing.ProductId)
                        && i.Order.OrderStatus == "delivered"
                        && (i.Order.CreatedAt >= similarStartUtc || i.Order.Shipments.Any(s => s.SellerId == sellerId && s.DeliveredAt >= similarStartUtc))
                        && (locationId == null || i.FulfilledLocationId == locationId))
                    .Select(i => new
                    {
                        i.FulfilledLocationId,
                        DeliveredAt = i.Order.Shipments.Where(s => s.SellerId == sellerId)
                            .Select(s => s.DeliveredAt).FirstOrDefault() ?? i.Order.CreatedAt,
                        Units = (long)i.Quantity * (i.UnitsPerLot ?? 1),
                        Test = i.Order.GuestEmail == RecommendationDemo.SimulatedSalesEmail || i.Order.Shipments.Any(s =>
                            s.ShipmentEvents.Any(e => e.EventDescription == TestDelivery.Completed))
                    }).ToListAsync(cancellationToken);
                similarRows.AddRange(await SellerBundleStock.DeliveredComponents(db, sellerId)
                    .Where(m => similarProductIds.Contains(m.Inventory.ProductId)
                        && (m.ReferenceOrder!.CreatedAt >= similarStartUtc
                            || m.ReferenceOrder.Shipments.Any(s => s.SellerId == sellerId && s.DeliveredAt >= similarStartUtc))
                        && (locationId == null || m.LocationId == locationId))
                    .Select(m => new
                    {
                        FulfilledLocationId = m.LocationId,
                        DeliveredAt = m.ReferenceOrder!.Shipments.Where(s => s.SellerId == sellerId)
                            .Select(s => s.DeliveredAt).FirstOrDefault() ?? m.ReferenceOrder.CreatedAt,
                        Units = -(long)m.QuantityChange,
                        Test = m.ReferenceOrder.GuestEmail == RecommendationDemo.SimulatedSalesEmail || m.ReferenceOrder.Shipments.Any(s =>
                            s.ShipmentEvents.Any(e => e.EventDescription == TestDelivery.Completed))
                    }).ToListAsync(cancellationToken));
                var similarDaily = similarRows.Where(s => s.DeliveredAt >= similarStartUtc && s.DeliveredAt <= refreshedAt
                        && (!excludeSimulatedSales || !s.Test))
                    .GroupBy(s => DateOnly.FromDateTime(calendar.ToLocal(s.DeliveredAt)))
                    .ToDictionary(g => g.Key, g => (int)Math.Min(int.MaxValue, g.Sum(s => s.Units)));
                var categorySeries = Enumerable.Range(0, Math.Max(0, localToday.DayNumber - similarStartDay.DayNumber))
                    .Select(offset => { var day = similarStartDay.AddDays(offset); return new ForecastDailyObservation(day, similarDaily.GetValueOrDefault(day)); })
                    .ToArray();
                statistics = DemandForecastMath.Calculate(categorySeries, localToday, settings.Value, factors);
                similarEstimate = statistics is not null;
            }
        }
        var period = statistics?.Periods.FirstOrDefault(p => p.Days == horizonDays);
        var hasEvidence = period is not null;
        var low = period?.Low; var midpoint = period?.Expected; var high = period?.High;
        var recentStart=localToday.AddDays(-30);
        var recentSales = daily.Where(d => d.Day >= recentStart).Sum(d => (long)d.Units);

        var stockForScope = locationId is long stockLocation
            ? stockByLocation.GetValueOrDefault(stockLocation)
            : null;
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
        var evidence = similarEstimate
            ? $"Estimate from similar products in {product.CategoryName}, based on {daily.Length} Jordan-local days of delivered sales."
            : hasEvidence
            ? $"Delivered Stock Mind orders · last {daily.Length} local days · {salesTotal:N0} units. {statistics!.ConfidenceReason}"
            : locationId is not null && salesRows.Any(s => s.FulfilledLocationId is null)
                ? "No delivered sales are mapped to this location. Older or unassigned sales remain unknown and are not attributed to this location."
                : product.CreatedAt > windowStart
                    ? "Fewer than 28 local days or 10 delivered units in 90 days. An estimate needs more recorded sales."
                    : "Insufficient local sales history for a reliable estimate. This is not proof of zero market demand.";

        var byLocation = locations.Select(location =>
        {
            var ownSales = salesRows.Where(s => s.FulfilledLocationId == location.LocationId).ToList();
            var hasLocationEvidence = ownSales.Count > 0 && ownSales.Sum(s => Math.Max(0, s.Units)) > 0;
            var locationMid = hasLocationEvidence
                ? Scale(ownSales.Where(s => DateOnly.FromDateTime(calendar.ToLocal(s.DeliveredAt)) >= recentStart)
                    .Sum(s => Math.Max(0, s.Units)), horizonDays)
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
                hasLocationEvidence ? (int)Math.Min(int.MaxValue, ownSales.Where(s => DateOnly.FromDateTime(calendar.ToLocal(s.DeliveredAt)) >= recentStart)
                    .Sum(s => Math.Max(0, s.Units))) : null,
                locationMid, salesStatus);
        }).ToList();
        var unassignedUnits = salesRows.Where(s => s.FulfilledLocationId is null).Sum(s => Math.Max(0, s.Units));
        if (salesRows.Any(s => s.FulfilledLocationId is null))
            byLocation.Add(new DemandForecastStockRow(null, "Location unknown", 0, 0, 0,
                (int)Math.Min(int.MaxValue, unassignedUnits), null,
                "Delivered sales exist, but their fulfillment location was not recorded."));

        var historyStart=localToday.AddDays(-Math.Min(56,daily.Length));
        var history = Enumerable.Range(0, Math.Min(56,daily.Length)).Select(index =>
        {
            var day=historyStart.AddDays(index);
            var start=calendar.ToUtc(day.ToDateTime(TimeOnly.MinValue));
            var end=calendar.ToUtc(day.AddDays(1).ToDateTime(TimeOnly.MinValue));
            return new DemandForecastHistoryPoint(start,end,day.ToString("dd MMM"),dailyTotals.GetValueOrDefault(day));
        }).ToList();

        var displayedWindowStart = similarEstimate
            ? calendar.ToUtc(localToday.AddDays(-Math.Max(28, settings.Value.HistoryDays)).ToDateTime(TimeOnly.MinValue))
            : windowStart;
        return new DemandForecastReport(product.ProductId, product.ProductName, product.Sku,
            product.CategoryName, horizonDays, locationId, scopeName, displayedWindowStart,
            refreshedAt, Math.Max(0, available), Math.Max(0, reserved), Math.Max(0, incoming),
            (int)Math.Min(int.MaxValue, recentSales),
            low, midpoint, high, hasEvidence, evidence,
            "Jordan local delivery date (Asia/Amman); legacy orders without a delivery timestamp use their order date.",
                byLocation, history) { IncludesTestDeliveries = relevantSales.Any(s => s.Test), Statistics = statistics,
                SelectedFactors = factors, IsSimilarItemEstimate = similarEstimate };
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
