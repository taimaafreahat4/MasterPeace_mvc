using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using StockMind.Models;

namespace StockMind.Data;

public static class CatalogPhotoRefresh
{
    public static async Task<int> ApplyAsync(StockMindDb db, string contentRoot, bool saveBackup = true)
    {
        // Validate the entire replacement set before changing a stored image.
        foreach (var department in MarketplaceCatalog.Departments)
            foreach (var variant in new[] { 1, 2 })
            {
                var image = CatalogPhotography.Image(department.Name, variant)!;
                if (!File.Exists(Path.Combine(contentRoot, "wwwroot", image.TrimStart('/'))))
                    throw new InvalidOperationException($"Missing catalog photograph: {image}");
            }
        await using var transaction = await Commerce.Lock(db);
        var products = await db.Products.Include(p => p.Category).Include(p => p.ProductImages)
            .Where(p => p.Sku != null && p.Sku.StartsWith(MarketplaceCatalog.DemoPrefix)).ToListAsync();
        var productIds = products.Select(p => p.ProductId).ToArray();
        var uploaded = (await db.ListingPhotos.Where(p => productIds.Contains(p.ProductId))
            .Select(p => p.ProductId).ToListAsync()).ToHashSet();
        if (saveBackup && products.Count > 0)
        {
            var directory = Path.Combine(contentRoot, "App_Data", "CatalogPhotoBackups");
            Directory.CreateDirectory(directory);
            await File.WriteAllTextAsync(Path.Combine(directory, $"catalog-{DateTime.UtcNow:yyyyMMdd-HHmmssfff}.json"),
                JsonSerializer.Serialize(products.Select(p => new { p.ProductId, p.ProductName, p.Description,
                    Images = p.ProductImages.Select(i => new { i.ImageId, i.ImageUrl, i.IsPrimary }) }), new JsonSerializerOptions { WriteIndented = true }));
        }
        var count = 0;
        foreach (var product in products)
        {
            if (uploaded.Contains(product.ProductId)) continue;
            var primary = product.ProductImages.FirstOrDefault(i => i.IsPrimary);
            if (primary is null || !(primary.ImageUrl.StartsWith("/catalog/discover/", StringComparison.Ordinal)
                || primary.ImageUrl.StartsWith("/catalog/photography/", StringComparison.Ordinal))) continue;
            var variant = product.Sku!.EndsWith("-2", StringComparison.Ordinal) ? 2 : 1;
            var image = CatalogPhotography.Image(product.Category.CategoryName, variant);
            var name = CatalogPhotography.Name(product.Category.CategoryName, variant);
            if (image is null || name is null) continue;
            var description = CatalogPhotography.Description(name, product.Category.CategoryName);
            if (primary.ImageUrl == image && product.ProductName == name && product.Description == description) continue;
            primary.ImageUrl = image;
            product.ProductName = name;
            product.Description = description;
            product.UpdatedAt = DateTime.UtcNow;
            count++;
        }
        var store = await db.SellerProfiles.Include(s => s.User)
            .SingleOrDefaultAsync(s => s.User.Email == "discover-demo@stockmind.example.invalid");
        if (store?.StoreName == "StockMind Demo Store")
        {
            store.StoreName = "StockMind Collection";
            store.Description = "Fashion, accessories and everyday essentials in one collection.";
            store.User.FullName = "StockMind Collection";
        }
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return count;
    }
}
