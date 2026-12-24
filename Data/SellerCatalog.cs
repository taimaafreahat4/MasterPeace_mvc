using Microsoft.EntityFrameworkCore;
using StockMind.Models.Database;

namespace StockMind.Data;

internal static class SellerCatalog
{
    public static async Task<Category?> ResolveStoreCategoryAsync(StockMindDb db, string? businessCategory,
        CancellationToken cancellationToken = default)
    {
        var categories = await db.Categories.AsNoTracking().Where(c => c.IsActive).ToListAsync(cancellationToken);
        return MatchStoreCategory(categories, businessCategory);
    }

    public static Category? MatchStoreCategory(IReadOnlyList<Category> activeCategories, string? businessCategory)
    {
        if (string.IsNullOrWhiteSpace(businessCategory)) return null;

        var value = businessCategory.Trim();
        var exactMatch = activeCategories.FirstOrDefault(c =>
            string.Equals(c.CategoryName, value, StringComparison.OrdinalIgnoreCase));
        if (exactMatch is not null) return exactMatch;

        var legacyNames = value.ToLowerInvariant() switch
        {
            "electronics" => new[] { "Electronics" },
            "home" => new[] { "Home & Kitchen", "Home & Living" },
            "clothes" or "fashion" => new[] { "Clothing" },
            "books" => new[] { "Books", "Office Supplies" },
            "toys_baby" => new[] { "Kids & Baby", "Toys & Baby" },
            "cosmetics" => new[] { "Beauty & Personal Care", "Cosmetics" },
            "accessories" => new[] { "Accessories", "Bags & Accessories" },
            "sports" => new[] { "Sports & Outdoors", "Sports" },
            "grocery" => new[] { "Groceries" },
            _ => Array.Empty<string>()
        };

        foreach (var name in legacyNames)
        {
            var match = activeCategories.FirstOrDefault(c =>
                string.Equals(c.CategoryName, name, StringComparison.OrdinalIgnoreCase));
            if (match is not null) return match;
        }

        return null;
    }
}
