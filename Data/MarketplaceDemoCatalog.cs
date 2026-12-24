using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using StockMind.Models;
using StockMind.Models.Database;

namespace StockMind.Data;

public static class MarketplaceDemoCatalog
{
    public static async Task<(int Categories, int Products)> CreateAsync(StockMindDb db)
    {
        await using var transaction = await Commerce.Lock(db);
        var moderator = await db.Users.Where(u => u.AccountStatus == "active" && u.Role.RoleName == "admin")
            .OrderBy(u => u.UserId).FirstOrDefaultAsync()
            ?? throw new InvalidOperationException("An active admin is required to approve the demonstration catalog.");
        var now = DateTime.UtcNow;
        const string email = "discover-demo@stockmind.example.invalid";
        var seller = await db.SellerProfiles.Include(s => s.User).SingleOrDefaultAsync(s => s.User.Email == email);
        if (seller is null)
        {
            var roleId = await db.Roles.Where(r => r.RoleName == "seller").Select(r => r.RoleId).SingleAsync();
            var user = new User { FullName = "StockMind Collection", Email = email, RoleId = roleId,
                AccountStatus = "active", EmailVerified = true, CreatedAt = now, UpdatedAt = now };
            user.PasswordHash = new PasswordHasher<User>().HashPassword(user, Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"));
            seller = new SellerProfile { User = user, StoreName = "StockMind Collection", VerificationStatus = "approved",
                Description = "Fashion, accessories and everyday essentials in one collection.",
                Country = "Jordan", City = "Amman", BusinessCategory = "General retail", CreatedAt = now };
            db.SellerProfiles.Add(seller);
            await db.SaveChangesAsync();
        }
        var categories = await db.Categories.ToDictionaryAsync(c => c.CategoryName, StringComparer.OrdinalIgnoreCase);
        var addedCategories = 0;
        foreach (var entry in MarketplaceCatalog.Departments)
        {
            if (categories.ContainsKey(entry.Name)) continue;
            var category = new Category { CategoryName = entry.Name, IsActive = true,
                ParentCategory = entry.Parent is { } parent ? categories[parent] : null };
            db.Categories.Add(category);
            categories.Add(entry.Name, category);
            addedCategories++;
        }
        await db.SaveChangesAsync();
        var existing = (await db.Products.Where(p => p.SellerId == seller.SellerId && p.Sku != null)
            .Select(p => p.Sku!).ToListAsync()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var added = 0;
        for (var index = 0; index < MarketplaceCatalog.Departments.Length; index++)
        {
            var entry = MarketplaceCatalog.Departments[index];
            for (var variant = 1; variant <= 2; variant++)
            {
                var key = new string(entry.Name.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
                var sku = $"{MarketplaceCatalog.DemoPrefix}{key}-{variant}";
                if (!existing.Add(sku)) continue;
                var quantity = 24 + (index % 6) * 8 + variant * 4;
                var price = entry.Price + (variant - 1) * 2;
                var product = new Product { Seller = seller, Category = categories[entry.Name], Sku = sku,
                    ProductName = CatalogPhotography.Name(entry.Name, variant)!,
                    Description = CatalogPhotography.Description(CatalogPhotography.Name(entry.Name, variant)!, entry.Name),
                    ProductCondition = "New", ApprovalStatus = "approved", Status = "active", SubmittedAt = now,
                    ReviewedAt = now, ReviewedByUserId = moderator.UserId, CreatedAt = now, UpdatedAt = now,
                    Inventory = new Inventory { AvailableQuantity = quantity, UnitCost = decimal.Round(price * .4m, 2), LastUpdated = now } };
                product.ProductImages.Add(new ProductImage { ImageUrl = CatalogPhotography.Image(entry.Name, variant)!, IsPrimary = true, SortOrder = 0 });
                product.Listings.Add(new Listing { SellingMethod = "regular", UnitPrice = price, ListingQuantity = quantity,
                    MinOrderQuantity = 1, Status = "active", PublishedAt = now });
                product.ModerationActions.Add(new ModerationAction { ModeratorUserId = moderator.UserId,
                    ActionType = "approve", Reason = "Approved demonstration listing for the expanded marketplace catalog.", CreatedAt = now });
                db.Products.Add(product);
                added++;
            }
        }
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return (addedCategories, added);
    }
}
