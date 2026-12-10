using Microsoft.EntityFrameworkCore;
using StockMind.Models.Database;

namespace StockMind.Data;

internal static class SellerOutfitExample
{
    public static async Task<long?> PrepareAsync(StockMindDb db, long sellerId, long dressId,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await Commerce.Lock(db);
        var dress = await db.Products.Include(p => p.Inventory).Include(p => p.Seller)
            .SingleOrDefaultAsync(p => p.ProductId == dressId && p.SellerId == sellerId
                && p.Status == "active" && p.ApprovalStatus == "approved"
                && p.Seller.VerificationStatus == "approved", cancellationToken);
        if (dress?.Inventory is not { } dressStock || !SellerBundleStock.IsDress(dress.ProductName)
            || SellerBundleStock.IsBundle(dress) || dressStock.AvailableQuantity <= dressStock.ReservedQuantity)
            return null;

        var now = DateTime.UtcNow;
        var locations = await db.SellerLocations.Where(l => l.SellerId == sellerId && l.IsActive)
            .OrderByDescending(l => l.IsPrimary).ThenBy(l => l.LocationId).ToListAsync(cancellationToken);
        if (locations.Count == 0)
        {
            if (string.IsNullOrWhiteSpace(dress.Seller.City)
                || await db.SellerLocations.AnyAsync(l => l.SellerId == sellerId, cancellationToken)) return null;
            var primary = new SellerLocation
            {
                SellerId = sellerId, Name = "Main store", City = dress.Seller.City, Country = dress.Seller.Country,
                Address = dress.Seller.LocationDetails is { Length: > 250 } address ? address[..250] : dress.Seller.LocationDetails,
                IsPrimary = true, IsActive = true, CreatedAt = now
            };
            db.SellerLocations.Add(primary);
            var stock = await db.Inventories.Where(i => i.Product.SellerId == sellerId).ToListAsync(cancellationToken);
            db.ProductLocationInventories.AddRange(stock.Select(item => new ProductLocationInventory
            {
                ProductId = item.ProductId, Location = primary, AvailableQuantity = item.AvailableQuantity,
                ReservedQuantity = item.ReservedQuantity, LastUpdated = now
            }));
            await db.SaveChangesAsync(cancellationToken);
        }
        if (!await db.ProductLocationInventories.AnyAsync(row => row.ProductId == dressId, cancellationToken))
        {
            await SellerLocationInventory.EnsureSynchronizedAsync(db, sellerId, dressId, dressStock, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        }
        var locationId = await db.ProductLocationInventories.AsNoTracking()
            .Where(row => row.ProductId == dressId && row.Location.SellerId == sellerId && row.Location.IsActive
                && row.AvailableQuantity > row.ReservedQuantity)
            .OrderByDescending(row => row.AvailableQuantity - row.ReservedQuantity)
            .Select(row => (long?)row.LocationId).FirstOrDefaultAsync(cancellationToken);
        if (locationId is null) return null;

        var sku = $"SM-OUTFIT-GLASSES-{sellerId}";
        var glasses = await db.Products.SingleOrDefaultAsync(p => p.Sku == sku && p.SellerId == sellerId, cancellationToken);
        if (glasses is null)
        {
            glasses = new Product
            {
                SellerId = sellerId, CategoryId = dress.CategoryId, ProductName = "Classic Sunglasses", Sku = sku,
                ProductCondition = "New", Status = "draft", ApprovalStatus = "pending",
                Description = "An accessory stocked for the dress and sunglasses bundle.",
                CreatedAt = now, UpdatedAt = now, SubmittedAt = now,
                Inventory = new Inventory { AvailableQuantity = 10, LastUpdated = now }
            };
            glasses.LocationInventories.Add(new ProductLocationInventory
            {
                LocationId = locationId.Value, AvailableQuantity = 10, LastUpdated = now
            });
            glasses.Listings.Add(new Listing
            {
                SellingMethod = "regular", UnitPrice = 2m, ListingQuantity = 10,
                MinOrderQuantity = 1, Status = "draft", FulfillmentLocationId = locationId.Value
            });
            glasses.Inventory.InventoryMovements.Add(new InventoryMovement
            {
                MovementType = "adjustment", QuantityChange = 10, LocationId = locationId,
                Reason = "Stock added for the sunglasses bundle example.", CreatedAt = now
            });
            db.Products.Add(glasses);
            await db.SaveChangesAsync(cancellationToken);
        }

        var pair = await db.SellerProductComplements.SingleOrDefaultAsync(p => p.SellerId == sellerId
            && p.ProductId == dressId && p.ComplementProductId == glasses.ProductId, cancellationToken);
        if (pair is null)
            db.SellerProductComplements.Add(new SellerProductComplement
            {
                SellerId = sellerId, ProductId = dressId, ComplementProductId = glasses.ProductId,
                ProductUnitsPerBundle = 1, ComplementUnitsPerBundle = 1,
                ConfirmedReason = SellerBundleStock.OutfitReason, IsActive = true, CreatedAt = now
            });
        else pair.IsActive = true;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return locationId;
    }
}
