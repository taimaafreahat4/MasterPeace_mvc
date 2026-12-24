using Microsoft.EntityFrameworkCore;
using StockMind.Data;
using StockMind.Models;

namespace StockMind.Services;

public sealed class PurchaseEvidenceService(StockMindDb db)
{
    public async Task<PurchaseEvidenceSnapshot> LoadAsync(long sellerId, PurchaseForm form, PurchaseSubstitute? substitute,
        string? city, string? country, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var recent = now.AddDays(-30);
        var earliest = now.AddDays(-90);
        var area = City(form.Planning.Channel == PurchaseChannel.StockMind ? form.Planning.CustomerCity : null) ?? City(city);
        var normalizedCity = area?.ToUpperInvariant();
        var normalizedCountry = City(country)?.ToUpperInvariant();
        var allDeliveries = db.OrderItems.AsNoTracking()
            .Where(i => i.Order.OrderStatus == "delivered"
                && i.Order.GuestEmail != RecommendationDemo.SimulatedSalesEmail
                && !i.Order.Shipments.Any(shipment => shipment.ShipmentEvents.Any(e => e.EventDescription == TestDelivery.Completed))
                && (i.Listing.Product.Sku == null || !i.Listing.Product.Sku.StartsWith(SellerBundleStock.SkuPrefix)))
            .Select(i => new Delivery
            {
                OrderId = i.OrderId, ProductId = i.Listing.ProductId,
                SellerId = i.SellerId, LocationId = i.FulfilledLocationId, City = i.Order.ShippingCity,
                Country = i.Order.ShippingCountry,
                DeliveredAt = i.Order.Shipments.Where(s => s.SellerId == i.SellerId).Max(s => s.DeliveredAt) ?? i.Order.CreatedAt,
                Units = (long)i.Quantity * (i.UnitsPerLot ?? 1)
            })
            .Where(i => i.DeliveredAt >= earliest && i.DeliveredAt <= now && i.Units > 0);
        var equivalent = substitute is null ? null : await Sample(allDeliveries.Where(i => i.SellerId == sellerId
            && i.ProductId == substitute.ProductId && (form.LocationId == null || i.LocationId == form.LocationId)),
            recent, cancellationToken);

        var name = form.ProductName.Trim().ToUpperInvariant();
        var offers = await Commerce.Available(db)
            .Where(l => l.Product.CategoryId == form.CategoryId && l.Product.SellerId != sellerId
                && l.Product.ProductCondition == "New" && l.Product.ProductName.Trim().ToUpper() == name
                && l.Product.Inventory != null
                && l.Product.Inventory.AvailableQuantity - l.Product.Inventory.ReservedQuantity
                    >= (l.SellingMethod == "whole_lot" ? l.LotUnits ?? int.MaxValue : l.MinOrderQuantity)
                && l.ListingQuantity >= (l.SellingMethod == "whole_lot" ? l.LotUnits ?? int.MaxValue : l.MinOrderQuantity)
                && (l.SellingMethod == "whole_lot" ? l.LotPrice > 0 && l.LotUnits > 0 : l.UnitPrice > 0))
            .Select(l => new
            {
                l.ListingId, l.Product.SellerId, l.UnitPrice, l.LotPrice, l.LotUnits, l.SellingMethod,
                City = l.FulfillmentLocation != null ? l.FulfillmentLocation.City : l.Product.Seller.City,
                Country = l.FulfillmentLocation != null ? l.FulfillmentLocation.Country : l.Product.Seller.Country
            }).ToListAsync(cancellationToken);
        var regular = offers.Where(l => l.SellingMethod != "whole_lot" && l.UnitPrice.HasValue).ToArray();
        var local = regular.Where(l => normalizedCity is not null && string.Equals(area, City(l.City), StringComparison.OrdinalIgnoreCase)
            && (normalizedCountry is null || string.Equals(country?.Trim(), City(l.Country), StringComparison.OrdinalIgnoreCase))).ToArray();
        var prices = regular.GroupBy(l => l.SellerId).Select(g => g.Min(l => l.UnitPrice!.Value)).Order().ToArray();
        var localPrices = local.GroupBy(l => l.SellerId).Select(g => g.Min(l => l.UnitPrice!.Value)).Order().ToArray();
        var wholeLot = offers.Where(l => l.SellingMethod == "whole_lot" && l.LotUnits is > 0 && l.LotUnits <= form.Quantity)
            .Select(l => new PurchaseMarketOffer(l.ListingId, l.LotPrice!.Value / l.LotUnits!.Value, l.LotPrice.Value, l.LotUnits.Value))
            .Where(l => l.UnitPrice < form.UnitCost).OrderBy(l => l.UnitPrice).ThenBy(l => l.LotPrice).FirstOrDefault();
        var market = new PurchaseMarketSnapshot(prices.Length, area is null ? null : localPrices.Length,
            Median(prices), Median(localPrices), prices.Count(price => price < form.SellingPrice),
            area is null ? null : localPrices.Count(price => price < form.SellingPrice), wholeLot);
        return new(equivalent, area, market);
    }

    private static async Task<PurchaseSalesSample> Sample(IQueryable<Delivery> sales, DateTime recent, CancellationToken token)
    {
        var totals = await Totals(sales, token);
        if (totals is null) return new(0, 0, 0, 0, 0);
        var current = await Totals(sales.Where(i => i.DeliveredAt >= recent), token);
        return new(totals.Orders, current?.Orders ?? 0, totals.Units, current?.Units ?? 0, totals.Products);
    }

    private static Task<SalesTotals?> Totals(IQueryable<Delivery> sales, CancellationToken token) => sales
        .GroupBy(_ => 1).Select(group => new SalesTotals(group.Select(i => i.OrderId).Distinct().Count(),
            group.Sum(i => i.Units), group.Select(i => i.ProductId).Distinct().Count())).SingleOrDefaultAsync(token);

    private static decimal? Median(decimal[] sorted) => sorted.Length == 0 ? null
        : (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2;

    private static string? City(string? value) =>
        string.IsNullOrWhiteSpace(value) || value.Contains('@') ? null : value.Trim();

    private sealed class Delivery
    {
        public long OrderId { get; init; }
        public long ProductId { get; init; }
        public long SellerId { get; init; }
        public long? LocationId { get; init; }
        public required string City { get; init; }
        public required string Country { get; init; }
        public DateTime DeliveredAt { get; init; }
        public long Units { get; init; }
    }
    private sealed record SalesTotals(int Orders, long Units, int Products);
}
