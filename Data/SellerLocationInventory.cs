using Microsoft.EntityFrameworkCore;
using StockMind.Models.Database;

namespace StockMind.Data;

internal sealed record FulfillmentAllocation(long? LocationId, int PurchaseQuantity);

internal static class SellerLocationInventory
{
    /// <summary>
    /// Keeps the location ledger aligned with the legacy product total while retaining location-level splits.
    /// The caller must hold Commerce.Lock while mutating stock.
    /// </summary>
    public static async Task EnsureSynchronizedAsync(StockMindDb db, long sellerId, long productId,
        Inventory aggregate, CancellationToken cancellationToken = default)
    {
        var locations = await db.SellerLocations.Where(l => l.SellerId == sellerId && l.IsActive)
            .OrderByDescending(l => l.IsPrimary).ThenBy(l => l.LocationId).ToListAsync(cancellationToken);
        if (locations.Count == 0) return;
        var rows = await db.ProductLocationInventories.Where(i => i.ProductId == productId
                && i.Location.SellerId == sellerId && i.Location.IsActive)
            .Include(i => i.Location).ToListAsync(cancellationToken);
        var primary = locations.FirstOrDefault(l => l.IsPrimary) ?? locations[0];
        if (rows.Count == 0)
        {
            rows.Add(new ProductLocationInventory
            {
                ProductId = productId, LocationId = primary.LocationId, Location = primary,
                AvailableQuantity = Math.Max(0, aggregate.AvailableQuantity),
                ReservedQuantity = Math.Max(0, aggregate.ReservedQuantity), LastUpdated = DateTime.UtcNow
            });
            db.ProductLocationInventories.Add(rows[0]);
            return;
        }

        Reconcile(rows, primary, aggregate.AvailableQuantity, reserved: false);
        Reconcile(rows, primary, aggregate.ReservedQuantity, reserved: true);
    }

    public static async Task<IReadOnlyList<FulfillmentAllocation>?> AllocateAsync(StockMindDb db, long sellerId,
        long productId, int purchaseQuantity, int unitsPerPurchase, long? requiredLocationId = null,
        CancellationToken cancellationToken = default)
    {
        var rows = await db.ProductLocationInventories.Where(i => i.ProductId == productId
                && i.Location.SellerId == sellerId && i.Location.IsActive
                && (requiredLocationId == null || i.LocationId == requiredLocationId))
            .Include(i => i.Location).OrderByDescending(i => i.Location.IsPrimary).ThenBy(i => i.LocationId)
            .ToListAsync(cancellationToken);
        if (rows.Count == 0) return null; // Seller has not configured a stock location yet.
        var remaining = purchaseQuantity;
        var result = new List<FulfillmentAllocation>();
        foreach (var row in rows)
        {
            var free = Math.Max(0, row.AvailableQuantity - row.ReservedQuantity);
            var capacity = free / Math.Max(1, unitsPerPurchase);
            var take = Math.Min(remaining, capacity);
            if (take <= 0) continue;
            row.AvailableQuantity -= checked(take * unitsPerPurchase);
            row.LastUpdated = DateTime.UtcNow;
            result.Add(new FulfillmentAllocation(row.LocationId, take));
            remaining -= take;
            if (remaining == 0) break;
        }
        return remaining == 0 ? result : [];
    }

    private static void Reconcile(List<ProductLocationInventory> rows, SellerLocation primary, int expected, bool reserved)
    {
        expected = Math.Max(0, expected);
        var total = rows.Sum(r => reserved ? r.ReservedQuantity : r.AvailableQuantity);
        var delta = expected - total;
        if (delta == 0) return;
        var primaryRow = rows.FirstOrDefault(r => r.LocationId == primary.LocationId);
        if (primaryRow is null)
        {
            primaryRow = new ProductLocationInventory
            {
                ProductId = rows[0].ProductId, LocationId = primary.LocationId, Location = primary,
                LastUpdated = DateTime.UtcNow
            };
            rows.Add(primaryRow);
        }
        if (delta > 0)
        {
            if (reserved) primaryRow.ReservedQuantity += delta; else primaryRow.AvailableQuantity += delta;
            primaryRow.LastUpdated = DateTime.UtcNow;
            return;
        }

        var remaining = -delta;
        foreach (var row in rows.OrderByDescending(r => r.LocationId == primary.LocationId))
        {
            var current = reserved ? row.ReservedQuantity : row.AvailableQuantity;
            var take = Math.Min(current, remaining);
            if (reserved) row.ReservedQuantity -= take; else row.AvailableQuantity -= take;
            row.LastUpdated = DateTime.UtcNow;
            remaining -= take;
            if (remaining == 0) break;
        }
    }
}
