using System.Globalization;
using Microsoft.EntityFrameworkCore;
using StockMind.Models.Database;

namespace StockMind.Data;

internal static class SellerBundleStock
{
    // Bundle listings use their own SKU and inventory row so the regular cart can carry one bundle per unit.
    public const string SkuPrefix = "SM-BUNDLE-";
    private const string ComponentSalePrefix = "Sold as part of bundle ";

    public static string Sku(long draftId) => SkuPrefix + draftId.ToString(CultureInfo.InvariantCulture);

    public static bool IsBundle(Product product) => product.Sku?.StartsWith(SkuPrefix, StringComparison.Ordinal) == true;

    public const string OutfitReason = "Offer a dress and sunglasses together as a ready-to-style outfit.";

    public static bool IsDress(string name) => name.Contains("dress", StringComparison.OrdinalIgnoreCase)
        || name.Contains("driss", StringComparison.OrdinalIgnoreCase) || name.Contains("فستان", StringComparison.Ordinal);

    public static bool IsSunglasses(string name) => name.Contains("sunglass", StringComparison.OrdinalIgnoreCase)
        || name.Contains("sun glass", StringComparison.OrdinalIgnoreCase)
        || name.Contains("نظارة شمس", StringComparison.Ordinal);

    public static IQueryable<InventoryMovement> DeliveredComponents(StockMindDb db, long sellerId)
        => db.InventoryMovements.AsNoTracking().Where(m => m.MovementType == "sale" && m.QuantityChange < 0
            && m.Reason != null && m.Reason.StartsWith(ComponentSalePrefix)
            && m.Inventory.Product.SellerId == sellerId && m.ReferenceOrder != null
            && m.ReferenceOrder.OrderStatus == "delivered");

    public static async Task<bool> ApplyReservationAsync(StockMindDb db, SellerBundleDraft draft, int quantity,
        Order? order = null, CancellationToken cancellationToken = default)
    {
        var components = new[]
        {
            (ProductId: draft.ProductId, Units: checked(quantity * draft.ProductUnitsPerBundle)),
            (ProductId: draft.ComplementProductId, Units: checked(quantity * draft.ComplementUnitsPerBundle))
        };
        var productIds = components.Select(component => component.ProductId).ToArray();
        var rows = await db.ProductLocationInventories.Include(row => row.Product.Inventory)
            .Where(row => productIds.Contains(row.ProductId) && row.Product.SellerId == draft.SellerId
                && row.LocationId == draft.LocationId)
            .ToDictionaryAsync(row => row.ProductId, cancellationToken);

        return ApplyReservedComponents(db, draft, components, rows, order);
    }

    internal static bool ApplyReservedComponents(StockMindDb db, SellerBundleDraft draft,
        IReadOnlyList<(long ProductId, int Units)> components, IReadOnlyDictionary<long, ProductLocationInventory> rows,
        Order? order)
    {
        foreach (var (productId, units) in components)
        {
            if (!rows.TryGetValue(productId, out var row) || row.Product.Inventory is not { } inventory
                || row.ReservedQuantity < units || inventory.ReservedQuantity < units
                || (order is not null && (row.AvailableQuantity < units || inventory.AvailableQuantity < units)))
                return false;
        }
        var now = DateTime.UtcNow;
        foreach (var (productId, units) in components)
        {
            var row = rows[productId];
            var inventory = row.Product.Inventory!;
            row.ReservedQuantity -= units;
            inventory.ReservedQuantity -= units;
            row.LastUpdated = inventory.LastUpdated = now;
            if (order is not null)
            {
                row.AvailableQuantity -= units;
                inventory.AvailableQuantity -= units;
            }
            db.InventoryMovements.Add(new InventoryMovement
            {
                Inventory = inventory, ReferenceOrder = order, LocationId = draft.LocationId,
                MovementType = order is null ? "bundle_release" : "sale",
                QuantityChange = order is null ? 0 : -units,
                Reason = order is null ? $"Released components from bundle {draft.BundleDraftId}." : $"{ComponentSalePrefix}{draft.BundleDraftId}.",
                CreatedAt = now
            });
        }
        return true;
    }

    public static async Task<bool> ConsumeAsync(StockMindDb db, Listing listing, int quantity, Order order,
        CancellationToken cancellationToken)
    {
        if (!long.TryParse(listing.Product.Sku!.AsSpan(SkuPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var id))
            return false;
        var draft = await db.SellerBundleDrafts.SingleOrDefaultAsync(d => d.BundleDraftId == id
            && d.SellerId == listing.Product.SellerId && d.LocationId == listing.FulfillmentLocationId
            && d.Status == "submitted", cancellationToken);
        if (draft is null || draft.Quantity < quantity
            || !await ApplyReservationAsync(db, draft, quantity, order, cancellationToken)) return false;

        draft.Quantity -= quantity;
        if (draft.Quantity == 0) draft.Status = "sold";
        return true;
    }
}
