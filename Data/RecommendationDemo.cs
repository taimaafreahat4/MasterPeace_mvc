using Microsoft.EntityFrameworkCore;
using StockMind.Models.Database;

namespace StockMind.Data;

internal static class RecommendationDemo
{
    public const string SkuPrefix = "SM-REC-DEMO-";
    public const string SimulatedSalesEmail = "recommendations@example.invalid";
    private const string OldNamePrefix = "Demo · ";
    private const string OldDescriptionSuffix = " Sample product for the local Stock Mind demo.";

    private sealed record Sample(string Key, string Name, string Description, string Photo, decimal Cost,
        decimal Price, int MainStock, int BranchStock, int MainSales, int BranchSales);

    private static readonly Sample[] Samples =
    [
        new("DRESS", "White summer dress", "Light summer dress for warm weather.",
            "/catalog/recommendations-dress.jpg", 14m, 29m, 44, 6, 9, 18),
        new("GLASSES", "Classic black sunglasses", "Black sunglasses for summer outfits.",
            "/catalog/recommendations-sunglasses.jpg", 2m, 5m, 76, 25, 12, 6),
        new("PULLOVER", "Brown knit pullover", "Brown collared knit top for a casual outfit.",
            "/catalog/pullover.webp", 8m, 16m, 28, 10, 7, 6),
        new("SHORTS", "Cream striped shorts", "Cream tailored striped shorts for casual outfits.",
            "/catalog/striped-shorts.webp", 5m, 12m, 43, 14, 8, 5)
    ];

    internal static async Task<int> NormalizeLegacyNamesAsync(StockMindDb db, CancellationToken cancellationToken = default)
    {
        var legacy = db.Products.Where(product => product.Sku != null && product.Sku.StartsWith(SkuPrefix)
            && (product.ProductName.StartsWith(OldNamePrefix)
                || product.Description != null && product.Description.EndsWith(OldDescriptionSuffix)));
        if (!await legacy.AnyAsync(cancellationToken)) return 0;

        await using var transaction = await Commerce.Lock(db);
        var products = await legacy.ToListAsync(cancellationToken);
        foreach (var product in products)
        {
            if (product.ProductName.StartsWith(OldNamePrefix, StringComparison.Ordinal))
                product.ProductName = product.ProductName[OldNamePrefix.Length..];
            if (product.Description?.EndsWith(OldDescriptionSuffix, StringComparison.Ordinal) == true)
                product.Description = product.Description[..^OldDescriptionSuffix.Length];
        }
        var productIds = products.Select(product => product.ProductId).ToArray();
        var samples = await db.OrderItems.Where(item => item.Order.GuestEmail == SimulatedSalesEmail
            && productIds.Contains(item.Listing.ProductId)
            && item.ProductNameSnapshot.StartsWith(OldNamePrefix)).ToListAsync(cancellationToken);
        foreach (var item in samples)
            if (item.ProductNameSnapshot.StartsWith(OldNamePrefix, StringComparison.Ordinal))
                item.ProductNameSnapshot = item.ProductNameSnapshot[OldNamePrefix.Length..];

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return products.Count;
    }

    public static async Task<int?> CreateAsync(StockMindDb db, long sellerId, Action<Product> approve,
        CancellationToken cancellationToken)
    {
        await using var transaction = await Commerce.Lock(db);
        var seller = await db.SellerProfiles.Include(s => s.User)
            .SingleOrDefaultAsync(s => s.SellerId == sellerId && s.VerificationStatus == "approved"
                && s.User.AccountStatus == "active", cancellationToken);
        if (seller is null) return null;

        if (await db.Products.AnyAsync(product => product.SellerId == sellerId
                && product.Sku != null && product.Sku.StartsWith(SkuPrefix), cancellationToken))
            return 0;

        var categoryId = await db.Categories.Where(category => category.IsActive && category.CategoryName == "Clothing")
            .Select(category => (int?)category.CategoryId).FirstOrDefaultAsync(cancellationToken);
        categoryId ??= await db.Categories.Where(category => category.IsActive).OrderBy(category => category.CategoryId)
            .Select(category => (int?)category.CategoryId).FirstOrDefaultAsync(cancellationToken);
        if (categoryId is not int category) return null;

        var now = DateTime.UtcNow;
        var locations = await db.SellerLocations.Where(location => location.SellerId == sellerId && location.IsActive)
            .OrderByDescending(location => location.IsPrimary).ThenBy(location => location.LocationId)
            .Take(2).ToListAsync(cancellationToken);
        while (locations.Count < 2)
        {
            var name = locations.Count == 0 ? "Demo main store" : "Demo branch";
            var location = new SellerLocation
            {
                SellerId = sellerId, Name = name, IsActive = true,
                City = seller.City, Country = seller.Country, CreatedAt = now
            };
            locations.Add(location);
            db.SellerLocations.Add(location);
        }
        await db.SaveChangesAsync(cancellationToken);

        var products = new Dictionary<string, Product>();
        foreach (var sample in Samples)
        {
            var product = new Product
            {
                Seller = seller, CategoryId = category, Sku = $"{SkuPrefix}{sample.Key}-{sellerId}",
                ProductName = sample.Name, ProductCondition = "New",
                Description = sample.Description,
                ApprovalStatus = "pending", Status = "draft", SubmittedAt = now,
                CreatedAt = now, UpdatedAt = now,
                Inventory = new Inventory
                {
                    AvailableQuantity = sample.MainStock + sample.BranchStock,
                    UnitCost = sample.Cost, LastUpdated = now
                }
            };
            product.ProductImages.Add(new ProductImage { ImageUrl = sample.Photo, IsPrimary = true });
            product.Listings.Add(new Listing
            {
                FulfillmentLocationId = locations[0].LocationId, SellingMethod = "regular",
                UnitPrice = sample.Price, ListingQuantity = sample.MainStock + sample.BranchStock,
                MinOrderQuantity = 1, Status = "draft"
            });
            product.LocationInventories.Add(new ProductLocationInventory
            {
                LocationId = locations[0].LocationId, AvailableQuantity = sample.MainStock, LastUpdated = now
            });
            product.LocationInventories.Add(new ProductLocationInventory
            {
                LocationId = locations[1].LocationId, AvailableQuantity = sample.BranchStock, LastUpdated = now
            });
            products.Add(sample.Key, product);
            db.Products.Add(product);
        }
        await db.SaveChangesAsync(cancellationToken);

        foreach (var product in products.Values) approve(product);

        void ConfirmPair(string first, string second, string reason) =>
            db.SellerProductComplements.Add(new SellerProductComplement
            {
                SellerId = sellerId, ProductId = products[first].ProductId,
                ComplementProductId = products[second].ProductId,
                ProductUnitsPerBundle = 1, ComplementUnitsPerBundle = 1,
                ConfirmedReason = reason, IsActive = true, CreatedAt = now
            });

        ConfirmPair("DRESS", "GLASSES", "Pair the white summer dress with classic sunglasses for an easy warm-weather outfit.");
        ConfirmPair("PULLOVER", "SHORTS", "The brown knit top and cream shorts coordinate as a casual neutral outfit.");

        for (var branch = 0; branch < locations.Count; branch++)
        {
            var location = locations[branch];
            for (var week = 0; week < 3; week++)
            {
                var order = new Order
                {
                    OrderNumber = $"SM-RD-{sellerId}-{branch}-{week}", OrderStatus = "delivered",
                    GuestEmail = SimulatedSalesEmail,
                    ShippingName = "Stock Mind demo sale", ShippingCity = location.City ?? "Demo city",
                    ShippingCountry = location.Country ?? "Jordan", ShippingAddress = "Demo record",
                    DeliveryNotes = "Simulated sales history for recommendations. No payment was collected.",
                    CreatedAt = now.AddDays(-21 + week * 8)
                };
                foreach (var sample in Samples)
                {
                    var total = branch == 0 ? sample.MainSales : sample.BranchSales;
                    var units = total / 3 + (week < total % 3 ? 1 : 0);
                    var product = products[sample.Key];
                    order.OrderItems.Add(new OrderItem
                    {
                        ListingId = product.Listings.Single().ListingId, SellerId = sellerId,
                        ProductNameSnapshot = product.ProductName, SellingMethodSnapshot = "regular",
                        FulfilledLocationId = location.LocationId, Quantity = units, UnitPrice = sample.Price,
                        LineTotal = units * sample.Price
                    });
                }
                order.Subtotal = order.GrandTotal = order.OrderItems.Sum(item => item.LineTotal);
                db.Orders.Add(order);
            }
        }
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return products.Count;
    }
}
