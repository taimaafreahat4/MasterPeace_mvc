using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StockMind.Data;
using StockMind.Models;
using StockMind.Models.Database;
using Xunit;

namespace StockMind.PasswordRecovery.Tests;

public sealed class MarketplaceCatalogTests
{
    [Fact]
    public async Task DemoCatalogIsIdempotentAndPublicCategoriesIncludeTheirChildren()
    {
        await using var host = await PasswordRecoveryTestHost.StartAsync();
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<StockMindDb>();
        await db.Database.ExecuteSqlRawAsync("CREATE VIEW dbo.vw_HomeFeedback AS SELECT FeedbackID, UserID, DisplayName, Category, Rating, Message, SubmittedAt FROM dbo.SiteFeedback WHERE ApprovalStatus = 'approved'");
        db.Roles.Add(new Role { RoleName = "seller" });
        db.Users.Add(new User { Role = new Role { RoleName = "admin" }, FullName = "Catalog QA Admin",
            Email = "catalog-admin@example.invalid", PasswordHash = "unused", AccountStatus = "active",
            CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();
        var created = await MarketplaceDemoCatalog.CreateAsync(db);
        Assert.Equal(MarketplaceCatalog.Departments.Length, created.Categories);
        Assert.Equal(MarketplaceCatalog.Departments.Length * 2, created.Products);
        var repeated = await MarketplaceDemoCatalog.CreateAsync(db);
        Assert.Equal((0, 0), repeated);
        var categories = await db.Categories.ToListAsync();
        foreach (var category in categories)
        {
            var ids = CategoryTree.Descendants(categories, category.CategoryId);
            var expected = await db.Listings.CountAsync(l => ids.Contains(l.Product.CategoryId));
            Assert.True(expected >= 2);
            using var response = await host.Client.GetAsync($"/Market/Index?category={category.CategoryId}");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
            Assert.Contains($"<span>{expected}</span>", html);
            Assert.Contains("/catalog/photography/", html);
            Assert.DoesNotContain("Demo illustration", html);
            Assert.DoesNotContain("Sample catalog photo", html);
        }
        var accessory = categories.Single(c => c.CategoryName == "Accessories");
        var family = CategoryTree.Descendants(categories, accessory.CategoryId);
        var expectedAccessories = await db.Listings.CountAsync(l => family.Contains(l.Product.CategoryId));
        foreach (var term in new[] { "اكسسوارات", "الإكسسوارات", "Accessories", "ACCESSORIES" })
        {
            var output = WebUtility.HtmlDecode(await host.Client.GetStringAsync("/Market/Index?q=" + Uri.EscapeDataString(term)));
            Assert.Contains($"<span>{expectedAccessories}</span> <span>products</span>", output);
        }
        var electronics = await host.Client.GetStringAsync("/Market/Index?q=" + Uri.EscapeDataString("سماعات"));
        Assert.Contains("Headphones", electronics);
        var mixed = await host.Client.GetStringAsync("/Market/Index?q=" + Uri.EscapeDataString("سماعات black"));
        Assert.Contains("Black Over-Ear Headphones", mixed);
        Assert.DoesNotContain("Silver Wired Headphones", mixed);
        var searchPage = await host.Client.GetStringAsync("/Market/Index");
        Assert.Contains("bi-camera", searchPage);
        var token = System.Text.RegularExpressions.Regex.Match(searchPage, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        Assert.NotEmpty(token);
        async Task<string[]> FindPhotos(byte[] imageBytes)
        {
            using var upload = new MultipartFormDataContent();
            upload.Add(new StringContent(WebUtility.HtmlDecode(token)), "__RequestVerificationToken");
            upload.Add(new ByteArrayContent(imageBytes), "photo", "dress.jpg");
            using var response = await host.Client.PostAsync("/Market/SearchPhoto", upload);
            response.EnsureSuccessStatusCode();
            using var result = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var key = result.RootElement.GetProperty("photo").GetString();
            var photos = await host.Client.GetStringAsync("/Market/Index?photo=" + key);
            Assert.Contains("Photo search", photos);
            var results = photos.Split("id=\"marketplace-results\"").Last();
            return System.Text.RegularExpressions.Regex.Matches(results, "src=\"(/catalog/photography/[^\"]+)\"")
                .Select(m => m.Groups[1].Value).Distinct().ToArray();
        }
        var photoUrl = CatalogPhotography.Image("Dresses")!;
        var dressBytes = await host.Client.GetByteArrayAsync(photoUrl);
        // Dresses and Women share a primary photo. Both exact matches precede the alternative dress.
        var matches = await FindPhotos(dressBytes);
        Assert.Contains(photoUrl, matches.Take(2));
        Assert.Contains(CatalogPhotography.Image("Women")!, matches.Take(2));
        Assert.Contains(CatalogPhotography.Image("Dresses", 2)!, matches);
        Assert.DoesNotContain(CatalogPhotography.Image("Electronics")!, matches);
        using var original = SkiaSharp.SKBitmap.Decode(dressBytes);
        using var scaled = original.Resize(new SkiaSharp.SKImageInfo(original.Width / 2, original.Height / 2),
            new SkiaSharp.SKSamplingOptions(SkiaSharp.SKFilterMode.Linear));
        using var jpeg = scaled.Encode(SkiaSharp.SKEncodedImageFormat.Jpeg, 85);
        Assert.Contains(photoUrl, (await FindPhotos(jpeg.ToArray())).Take(2));
        using var invalid = new MultipartFormDataContent();
        invalid.Add(new StringContent(WebUtility.HtmlDecode(token)), "__RequestVerificationToken");
        invalid.Add(new ByteArrayContent([1, 2, 3]), "photo", "broken.jpg");
        using var rejected = await host.Client.PostAsync("/Market/SearchPhoto", invalid);
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        var clothing = categories.Single(c => c.CategoryName == "Clothing");
        var clothingIds = CategoryTree.Descendants(categories, clothing.CategoryId);
        Assert.True(clothingIds.Length > 10);
        Assert.DoesNotContain(categories.Single(c => c.CategoryName == "Electronics").CategoryId, clothingIds);
        using var home = await host.Client.GetAsync("/Home/Index");
        Assert.Equal(HttpStatusCode.OK, home.StatusCode);
        Assert.Contains("home-discover-grid", await home.Content.ReadAsStringAsync());
        using var image = await host.Client.GetAsync(CatalogPhotography.Image("Dresses")!);
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.Equal("image/jpeg", image.Content.Headers.ContentType!.MediaType);
        var bytes = await image.Content.ReadAsByteArrayAsync();
        Assert.Equal(0xff, bytes[0]);
        Assert.Equal(0xd8, bytes[1]);
        Assert.Equal(created.Products, await db.ModerationActions.CountAsync());
        foreach (var department in MarketplaceCatalog.Departments)
            foreach (var variant in new[] { 1, 2 })
            {
                using var photograph = await host.Client.GetAsync(CatalogPhotography.Image(department.Name, variant)!);
                Assert.Equal(HttpStatusCode.OK, photograph.StatusCode);
                Assert.StartsWith("image/", photograph.Content.Headers.ContentType!.MediaType);
                Assert.True((await photograph.Content.ReadAsByteArrayAsync()).Length > 5000);
            }

        var first = await db.Products.Include(p => p.Inventory).Include(p => p.ProductImages).FirstAsync();
        var originalQuantity = first.Inventory!.AvailableQuantity;
        first.ProductImages.Single().ImageUrl = "/catalog/discover/shirt-1.svg";
        first.ProductName = "Old illustration listing";
        await db.SaveChangesAsync();
        var root = host.Services.GetRequiredService<Microsoft.AspNetCore.Hosting.IWebHostEnvironment>().ContentRootPath;
        Assert.Equal(1, await CatalogPhotoRefresh.ApplyAsync(db, root, saveBackup: false));
        Assert.Equal(originalQuantity, first.Inventory.AvailableQuantity);
        Assert.StartsWith("/catalog/photography/", first.ProductImages.Single().ImageUrl);
        Assert.Equal(0, await CatalogPhotoRefresh.ApplyAsync(db, root, saveBackup: false));
    }
}
