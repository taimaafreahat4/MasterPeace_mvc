using Microsoft.EntityFrameworkCore;
using StockMind.Models.Database;

namespace StockMind.Data;

internal static class AccessoryDemoCatalog
{
    public const string SkuPrefix = "SM-ACCESSORY-DEMO-";

    private sealed record Sample(string Key, string Name, string Description, string Photo,
        decimal Cost, decimal Price, int Quantity);

    private static readonly Sample[] Samples =
    [
        new("LAYERED-GOLD", "Gold Layered Jewelry Set",
            "A layered gold-tone necklace set with matching earrings and bracelet, presented as a coordinated occasion look.",
            "/catalog/demo/accessories/gold-layered-jewelry-set.jpg", 18m, 45m, 12),
        new("CLOVER-CHAIN", "Gold Clover Bracelet and Chain Set",
            "A gold-tone accessory set with clover details, delicate chains, and matching bracelets.",
            "/catalog/demo/accessories/gold-clover-bracelet-chain-set.jpg", 7m, 18m, 20),
        new("SILVER-CRYSTAL", "Silver Crystal Jewelry Gift Set",
            "A silver-tone jewelry set with crystal details, including a necklace, earrings, and matching pieces.",
            "/catalog/demo/accessories/silver-crystal-jewelry-set.jpg", 13m, 32m, 8),
        new("THREE-TONE-BANGLES", "Three-Tone Bangle Set",
            "A set of three polished bangles in gold, rose-gold, and silver tones.",
            "/catalog/demo/accessories/three-tone-bangle-set.jpg", 6m, 15m, 15)
    ];

    public static async Task<int?> CreateAsync(StockMindDb db, long sellerId, Action<Product> approve,
        CancellationToken cancellationToken)
    {
        await using var transaction = await Commerce.Lock(db);
        var seller = await db.SellerProfiles.Include(profile => profile.User)
            .SingleOrDefaultAsync(profile => profile.SellerId == sellerId
                && profile.VerificationStatus == "approved" && profile.User.AccountStatus == "active",
                cancellationToken);
        if (seller is null) return null;

        var categoryId = await db.Categories.Where(category => category.IsActive
                && (category.CategoryName == "Accessories" || category.CategoryName == "Bags & Accessories"))
            .OrderBy(category => category.CategoryName == "Accessories" ? 0 : 1)
            .Select(category => (int?)category.CategoryId).FirstOrDefaultAsync(cancellationToken);
        if (categoryId is null) return null;

        if (await db.Products.AnyAsync(product => product.SellerId == sellerId
                && product.Sku != null && product.Sku.StartsWith(SkuPrefix), cancellationToken))
            return 0;

        var locationId = await db.SellerLocations.Where(location => location.SellerId == sellerId && location.IsActive)
            .OrderByDescending(location => location.IsPrimary).ThenBy(location => location.LocationId)
            .Select(location => (long?)location.LocationId).FirstOrDefaultAsync(cancellationToken);
        var now = DateTime.UtcNow;
        var products = new List<Product>(Samples.Length);
        foreach (var sample in Samples)
        {
            var product = new Product
            {
                SellerId = sellerId,
                Seller = seller,
                CategoryId = categoryId.Value,
                Sku = SkuPrefix + sample.Key + "-" + sellerId,
                ProductName = sample.Name,
                Description = sample.Description,
                ProductCondition = "New",
                ApprovalStatus = "pending",
                Status = "draft",
                SubmittedAt = now,
                CreatedAt = now,
                UpdatedAt = now,
                Inventory = new Inventory
                {
                    AvailableQuantity = sample.Quantity,
                    UnitCost = sample.Cost,
                    LastUpdated = now
                }
            };
            product.ProductImages.Add(new ProductImage { ImageUrl = sample.Photo, IsPrimary = true, SortOrder = 0 });
            product.Listings.Add(new Listing
            {
                FulfillmentLocationId = locationId,
                SellingMethod = "regular",
                UnitPrice = sample.Price,
                ListingQuantity = sample.Quantity,
                MinOrderQuantity = 1,
                Status = "draft"
            });
            if (locationId is long activeLocationId)
                product.LocationInventories.Add(new ProductLocationInventory
                {
                    LocationId = activeLocationId,
                    AvailableQuantity = sample.Quantity,
                    LastUpdated = now
                });
            products.Add(product);
        }

        db.Products.AddRange(products);
        await db.SaveChangesAsync(cancellationToken);
        foreach (var product in products) approve(product);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return products.Count;
    }
}
