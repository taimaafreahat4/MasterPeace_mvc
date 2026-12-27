using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using StockMind.Models.Database;
using Microsoft.Data.SqlClient;

namespace StockMind.Data;

internal static class Commerce
{
    public static IQueryable<Listing> Available(StockMindDb db) => db.Listings.AsNoTracking()
        .Include(l => l.Product).ThenInclude(p => p.ProductImages.Where(image => image.IsPrimary))
        .Include(l => l.Product.Category).Include(l => l.Product.Seller)
        .Include(l => l.Product.Inventory)
        .Where(l => l.Status == "active" && l.Product.Status == "active"
            && l.Product.ApprovalStatus == "approved" && l.Product.Category.IsActive
            && l.Product.Seller.VerificationStatus == "approved"
            && l.Product.Seller.User.AccountStatus == "active"
            && (l.ExpiresAt == null || l.ExpiresAt > DateTime.UtcNow)
            && (l.FulfillmentLocationId == null || l.FulfillmentLocation!.SellerId == l.Product.SellerId
                && l.FulfillmentLocation.IsActive
                && l.FulfillmentLocation.ProductInventories.Any(i => i.ProductId == l.ProductId
                    && i.AvailableQuantity - i.ReservedQuantity >= (l.SellingMethod == "whole_lot"
                        ? l.LotUnits ?? int.MaxValue : l.MinOrderQuantity))));

    public static decimal Price(Listing listing) => listing.SellingMethod == "whole_lot"
        ? listing.LotPrice!.Value : listing.UnitPrice!.Value;

    public static decimal UnitPrice(Listing listing) => listing.SellingMethod == "whole_lot"
        ? (listing.LotPrice ?? 0) / Math.Max(1, listing.LotUnits ?? 1) : listing.UnitPrice ?? 0;

    // Marketplace commission is accrued to the seller ledger; it is not a buyer checkout fee.
    public static decimal ServiceFee(decimal subtotal) => 0m;

    public static int Minimum(Listing listing) => listing.SellingMethod == "whole_lot" ? 1 : listing.MinOrderQuantity;

    public static int UnitsPerPurchase(Listing listing) => listing.SellingMethod == "whole_lot" ? listing.LotUnits!.Value : 1;

    private static int UnreservedUnits(Listing listing) => Math.Max(0, Math.Min(listing.ListingQuantity,
        (listing.Product.Inventory?.AvailableQuantity ?? 0) - (listing.Product.Inventory?.ReservedQuantity ?? 0)));

    // Resolve the same location limits as checkout in one query for all visible lines.
    public static async Task<Dictionary<long, int>> AvailableUnitsAsync(StockMindDb db, IEnumerable<Listing> listings)
    {
        var rows = listings.ToArray();
        var units = rows.ToDictionary(l => l.ListingId, UnreservedUnits);
        var located = rows.Where(l => l.FulfillmentLocationId.HasValue).ToArray();
        if (located.Length == 0) return units;
        var ids = located.Select(l => l.ListingId).ToArray();
        var stock = await db.Listings.Where(l => ids.Contains(l.ListingId))
            .Select(l => new {
                l.ListingId,
                Remaining = l.FulfillmentLocation!.ProductInventories
                    .Where(i => i.ProductId == l.ProductId && i.Location.IsActive && i.Location.SellerId == l.Product.SellerId)
                    .Select(i => i.AvailableQuantity - i.ReservedQuantity).FirstOrDefault()
            }).ToDictionaryAsync(l => l.ListingId, l => l.Remaining);
        foreach (var row in located)
            units[row.ListingId] = Math.Max(0, Math.Min(units[row.ListingId], stock.GetValueOrDefault(row.ListingId)));
        return units;
    }

    public static bool InStock(Listing listing, int quantity) =>
        quantity >= Minimum(listing) && (listing.SellingMethod != "whole_lot" || quantity == 1)
        && (long)quantity * UnitsPerPurchase(listing) <= UnreservedUnits(listing);

    public static async Task<bool> CanFulfillAsync(StockMindDb db, Listing listing, int quantity,
        CancellationToken cancellationToken = default)
    {
        if (!InStock(listing, quantity)) return false;
        if (listing.FulfillmentLocationId is not long locationId) return true;
        var units = (long)quantity * UnitsPerPurchase(listing);
        var stock = await db.ProductLocationInventories.AsNoTracking()
            .Where(i => i.ProductId == listing.ProductId && i.LocationId == locationId
                && i.Location.SellerId == listing.Product.SellerId && i.Location.IsActive)
            .Select(i => (long)i.AvailableQuantity - i.ReservedQuantity)
            .SingleOrDefaultAsync(cancellationToken);
        return units <= stock;
    }

    public static async Task<IDbContextTransaction> Lock(StockMindDb db)
    {
        var transaction = await db.Database.BeginTransactionAsync();
        try
        {
            await AcquireAsync(db, "StockMind.Commerce");
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    internal static async Task AcquireAsync(StockMindDb db, string resource, CancellationToken token = default)
    {
        try
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DECLARE @result int;
                EXEC @result = sys.sp_getapplock @Resource={resource}, @LockMode=N'Exclusive',
                    @LockOwner=N'Transaction', @LockTimeout=10000;
                IF @result < 0 THROW 50001, 'StockMind is busy. Please retry.', 1;
                """, token);
        }
        catch (SqlException ex) when (ex.Number == 50001)
        {
            throw new CommerceBusyException(ex);
        }
    }
}

internal sealed class CommerceBusyException(Exception inner) : Exception("The operation is busy. Retry shortly.", inner);


