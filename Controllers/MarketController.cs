using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StockMind.Data;
using StockMind.Models;
using StockMind.Models.Database;
using System.Text.Json;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Caching.Memory;
using StockMind.Services;

namespace StockMind.Controllers;

public sealed class MarketController(StockMindDb db) : StockController
{
    private const string GuestFavoritesSessionKey = "StockMind.GuestFavorites.ListingIds";

    private IQueryable<Listing> PublicOffers()
    {
        var catalog = Commerce.Available(db);
        return User.IsInRole("seller") ? catalog.Where(l => l.Product.Seller.UserId != UserId
            || l.Product.Sku != null && l.Product.Sku.StartsWith(SellerBundleStock.SkuPrefix)) : catalog;
    }

    [HttpPost, ValidateAntiForgeryToken, EnableRateLimiting("product-photo"), RequestSizeLimit(12 * 1024 * 1024)]
    public async Task<IActionResult> SearchPhoto(IFormFile? photo, [FromServices] CustomerAIService ai,
        [FromServices] IMemoryCache cache, CancellationToken cancellationToken)
    {
        if (photo is null) return BadRequest(new { message = "Choose a photo first." });
        MarketPhotoResults result;
        try { result = await ai.SearchMarketPhotoAsync(PublicOffers(), photo, cache, cancellationToken); }
        catch (InvalidOperationException error) { return BadRequest(new { message = error.Message }); }

        // Per-tab result keys keep simultaneous searches independent. Never put image data into the URL.
        var key = Guid.NewGuid().ToString("N");
        HttpContext.Session.SetString("market-photo", "active");
        cache.Set($"market:{HttpContext.Session.Id}:{key}", result, TimeSpan.FromMinutes(15));
        return Json(new { photo = key });
    }

    public async Task<IActionResult> Index([FromQuery] MarketplaceFilters filters, string? categoryName,
        CancellationToken cancellationToken)
    {
        const int pageSize = 6;
        var categories = await db.Categories.AsNoTracking().Where(c => c.IsActive)
            .OrderBy(c => c.CategoryName).ToListAsync(cancellationToken);
        var selected = filters.Category.HasValue
            ? categories.Find(c => c.CategoryId == filters.Category)
            : categories.Find(c => string.Equals(c.CategoryName, categoryName, StringComparison.OrdinalIgnoreCase));

        filters.Category = selected?.CategoryId;
        filters.Q = string.IsNullOrWhiteSpace(filters.Q) ? null : filters.Q.Trim();
        if (filters.Q is { Length: > 160 } longQuery) filters.Q = string.Concat(longQuery.EnumerateRunes().Take(160));
        filters.Offer = filters.Offer is "regular" or "whole_lot" or "wholesale" or "bundle" ? filters.Offer : null;
        filters.MinPrice = filters.MinPrice is >= 0 ? filters.MinPrice : null;
        filters.MaxPrice = filters.MaxPrice is >= 0 ? filters.MaxPrice : null;
        if (filters.MinPrice > filters.MaxPrice)
            (filters.MinPrice, filters.MaxPrice) = (filters.MaxPrice, filters.MinPrice);
        filters.MinStock = filters.MinStock is > 0 ? filters.MinStock : null;
        filters.Rating = filters.Rating is 4m or 4.5m ? filters.Rating : null;
        filters.City = string.IsNullOrWhiteSpace(filters.City) ? null : filters.City.Trim();
        filters.Sort = filters.Sort is "price-low" or "price-high" or "name" ? filters.Sort : "recommended";

        var catalog = PublicOffers();

        var counts = await catalog.GroupBy(l => l.Product.CategoryId)
            .Select(g => new { Id = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Id, g => g.Count, cancellationToken);
        var categoryCards = categories.Select(c => new MarketCategory(c.CategoryId, c.CategoryName,
            CategoryTree.Descendants(categories, c.CategoryId).Sum(id => counts.GetValueOrDefault(id)), c.ParentCategoryId)).ToArray();

        var categoryIds = selected is null ? [] : CategoryTree.Descendants(categories, selected.CategoryId);
        var categoryListings = selected is not null ? catalog.Where(l => categoryIds.Contains(l.Product.CategoryId)) : catalog;
        var matches = categoryListings;
        if (filters.Offer == "bundle")
            matches = matches.Where(l => l.Product.Sku != null && l.Product.Sku.StartsWith(SellerBundleStock.SkuPrefix));
        if (filters.Q is { } search)
        {
            var found = await MarketplaceSearch.MatchAsync(matches, categories, search, cancellationToken);
            matches = matches.Where(l => found.Contains(l.ListingId));
        }
        long[]? photoOrder = null;
        if (filters.Photo is { } token)
        {
            var cache = HttpContext.RequestServices.GetRequiredService<IMemoryCache>();
            if (Guid.TryParseExact(token, "N", out _) &&
                cache.TryGetValue($"market:{HttpContext.Session.Id}:{token}", out MarketPhotoResults? visual) && visual is not null)
            {
                photoOrder = visual.Products;
                matches = matches.Where(l => photoOrder.Contains(l.ProductId));
            }
            else
            {
                filters.Photo = null;
                matches = matches.Where(l => false);
                ViewData["PhotoExpired"] = true;
            }
        }

        var sellerRatings = db.Reviews.AsNoTracking().Where(r => r.ApprovalStatus == "approved")
            .GroupBy(r => r.OrderItem.SellerId)
            .Select(g => new { SellerId = g.Key, Average = g.Average(r => (decimal)r.Rating), Count = g.Count() });

        var offers = await matches.GroupBy(l => l.SellingMethod)
            .Select(g => new { Method = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Method, g => g.Count, cancellationToken);
        var results = matches.Select(l => new
        {
            Listing = l,
            City = l.FulfillmentLocation != null && l.FulfillmentLocation.City != null && l.FulfillmentLocation.City.Trim() != ""
                ? l.FulfillmentLocation.City.Trim()
                : (l.Product.Seller.City ?? "").Trim(),
            UnitPrice = l.SellingMethod == "whole_lot"
                ? l.LotPrice / (l.LotUnits > 0 ? l.LotUnits : null) : l.UnitPrice,
            Stock = (l.Product.Inventory == null ? 0 : l.Product.Inventory.AvailableQuantity - l.Product.Inventory.ReservedQuantity),
            LocationStock = l.FulfillmentLocationId == null ? (int?)null : l.FulfillmentLocation!.ProductInventories
                .Where(i => i.ProductId == l.ProductId)
                .Select(i => (int?)(i.AvailableQuantity - i.ReservedQuantity)).FirstOrDefault(),
            Rating = sellerRatings.Where(r => r.SellerId == l.Product.SellerId)
                .Select(r => (decimal?)r.Average).FirstOrDefault()
        });
        // EF Core cannot translate the aggregate over this availability query reliably. Load
        // only the facet scalars, then aggregate these small values in memory.
        var facetRows = await matches.Select(l => new
        {
            SellerId = l.Product.SellerId,
            LocationId = l.FulfillmentLocationId
        }).ToListAsync(cancellationToken);
        var facetSellerIds = facetRows.Select(row => row.SellerId).Distinct().ToArray();
        var facetLocationIds = facetRows.Where(row => row.LocationId.HasValue)
            .Select(row => row.LocationId!.Value).Distinct().ToArray();
        var locationCities = facetLocationIds.Length == 0
            ? new Dictionary<long, string?>()
            : await db.SellerLocations.AsNoTracking().Where(location => facetLocationIds.Contains(location.LocationId))
                .ToDictionaryAsync(location => location.LocationId, location => location.City, cancellationToken);
        var sellerCities = facetSellerIds.Length == 0
            ? new Dictionary<long, string?>()
            : await db.SellerProfiles.AsNoTracking().Where(seller => facetSellerIds.Contains(seller.SellerId))
                .ToDictionaryAsync(seller => seller.SellerId, seller => seller.City, cancellationToken);
        var cityRows = facetRows.Select(row => row.LocationId is long locationId
                && locationCities.TryGetValue(locationId, out var locationCity)
                && !string.IsNullOrWhiteSpace(locationCity)
                    ? locationCity.Trim()
                    : sellerCities.GetValueOrDefault(row.SellerId)?.Trim() ?? "")
            .Where(city => city.Length > 0)
            .GroupBy(city => city, StringComparer.OrdinalIgnoreCase)
            .Select(group => new MarketCity(group.Key, group.Count()))
            .OrderBy(city => city.Name, StringComparer.OrdinalIgnoreCase).ToList();
        var facetRatings = facetSellerIds.Length == 0
            ? new Dictionary<long, decimal>()
            : await sellerRatings.Where(r => facetSellerIds.Contains(r.SellerId))
                .ToDictionaryAsync(r => r.SellerId, r => r.Average, cancellationToken);
        var listingRatings = facetRows
            .Select(row => facetRatings.TryGetValue(row.SellerId, out var rating) ? (decimal?)rating : null)
            .Where(rating => rating >= 4m).ToArray();
        var ratingCounts = listingRatings.GroupBy(rating => rating >= 4.5m)
            .Select(group => new { High = group.Key, Count = group.Count() }).ToArray();
        var ratingFacets = new Dictionary<decimal, int>
        {
            [4m] = ratingCounts.Sum(r => r.Count),
            [4.5m] = ratingCounts.Where(r => r.High).Sum(r => r.Count)
        };

        if (filters.Offer == "wholesale") results = results.Where(l => l.Listing.SellingMethod == "whole_lot" || l.Listing.MinOrderQuantity > 1);
        else if (filters.Offer is { } offer && offer != "bundle") results = results.Where(l => l.Listing.SellingMethod == offer);
        if (filters.MinPrice is { } minPrice) results = results.Where(l => l.UnitPrice >= minPrice);
        if (filters.MaxPrice is { } maxPrice) results = results.Where(l => l.UnitPrice <= maxPrice);
        if (filters.MinStock is { } minStock)
            results = results.Where(l => l.Stock >= minStock && l.Listing.ListingQuantity >= minStock
                && (l.Listing.FulfillmentLocationId == null || l.LocationStock >= minStock));
        if (filters.City is { } city) results = results.Where(l => l.City == city);
        if (filters.Rating is { } rating) results = results.Where(l => l.Rating >= rating);

        var resultCount = await results.CountAsync(cancellationToken);
        var pageCount = Math.Max(1, (int)Math.Ceiling(resultCount / (double)pageSize));
        filters.Page = Math.Clamp(filters.Page, 1, pageCount);
        var sorted = filters.Trends
            ? results.OrderByDescending(l => l.Listing.OrderItems
                .Where(i => i.Order.OrderStatus != "cancelled" && i.Order.GuestEmail != RecommendationDemo.SimulatedSalesEmail)
                .Sum(i => (long?)i.Quantity) ?? 0).ThenByDescending(l => l.Listing.PublishedAt)
            : filters.Sort switch
            {
                "price-low" => results.OrderBy(l => l.UnitPrice),
                "price-high" => results.OrderByDescending(l => l.UnitPrice),
                "name" => results.OrderBy(l => l.Listing.Product.ProductName),
                _ => results.OrderByDescending(l => l.Listing.PublishedAt)
            };
        var byPhoto = photoOrder is not null && !filters.Trends && filters.Sort == "recommended";
        var offset = (filters.Page - 1) * pageSize;
        if (byPhoto)
        {
            var available = await results.Select(l => new { l.Listing.ListingId, l.Listing.ProductId }).ToListAsync(cancellationToken);
            var pageIds = available.OrderBy(l => Array.IndexOf(photoOrder!, l.ProductId)).ThenBy(l => l.ListingId)
                .Skip(offset).Take(pageSize).Select(l => l.ListingId).ToArray();
            offset = 0;
            sorted = results.Where(l => pageIds.Contains(l.Listing.ListingId)).OrderBy(l => l.Listing.ListingId);
        }
        var rows = await sorted.ThenBy(l => l.Listing.ListingId)
            .Skip(offset)
            .Take(pageSize).ToListAsync(cancellationToken);
        if (byPhoto)
            rows = rows.OrderBy(l => Array.IndexOf(photoOrder!, l.Listing.ProductId)).ToList();
        var sellerIds = rows.Select(l => l.Listing.Product.SellerId).Distinct().ToArray();
        var ratings = await sellerRatings.Where(r => sellerIds.Contains(r.SellerId)).ToDictionaryAsync(r => r.SellerId,
            r => new MarketSellerRating(r.Average, r.Count), cancellationToken);
        var listings = rows.Select(l => new MarketCard(l.Listing,
            Math.Max(0, Math.Min(Math.Min(l.Stock, l.Listing.ListingQuantity),
                l.Listing.FulfillmentLocationId == null ? int.MaxValue : l.LocationStock ?? 0)),
            ratings.GetValueOrDefault(l.Listing.Product.SellerId))).ToArray();
        var favorites = User.IsInRole("buyer")
            ? (await db.Favorites.Where(f => f.UserId == UserId).Select(f => f.ListingId).ToListAsync(cancellationToken)).ToHashSet()
            : ReadGuestFavorites(HttpContext.Session).ToHashSet();

        await LoadBundlePhotosAsync(listings.Select(card => card.Listing.Product), cancellationToken);
        return View(new MarketplaceView(filters, categoryCards,
            categoryCards.FirstOrDefault(c => c.Id == filters.Category), cityRows, listings, favorites, offers, ratingFacets,
            selected is null ? counts.Values.Sum() : categoryIds.Sum(id => counts.GetValueOrDefault(id)), resultCount, pageCount));
    }


    private async Task LoadBundlePhotosAsync(IEnumerable<Product> products, CancellationToken cancellationToken)
    {
        var ids = products.Where(SellerBundleStock.IsBundle)
            .Select(p => long.TryParse(p.Sku!.AsSpan(SellerBundleStock.SkuPrefix.Length), out var id) ? id : 0)
            .Where(id => id > 0).Distinct().ToArray();
        if (ids.Length == 0) return;

        // Uploaded photo routes belong to the original product, even for previously published bundles.
        var pairs = await db.SellerBundleDrafts.AsNoTracking()
            .Include(d => d.Product.ProductImages).Include(d => d.ComplementProduct.ProductImages)
            .Where(d => ids.Contains(d.BundleDraftId)
                && d.Product.SellerId == d.SellerId && d.ComplementProduct.SellerId == d.SellerId)
            .ToListAsync(cancellationToken);
        ViewData["BundlePhotos"] = pairs.ToDictionary(d => (d.SellerId, SellerBundleStock.Sku(d.BundleDraftId)),
            d => new[] {
                (Name: d.Product.ProductName, Url: ProductPresentation.Image(d.Product)),
                (Name: d.ComplementProduct.ProductName, Url: ProductPresentation.Image(d.ComplementProduct))
            });
    }

    public async Task<IActionResult> Details(long id)
    {
        var listing = await Commerce.Available(db).SingleOrDefaultAsync(l => l.ListingId == id);
        if (listing is not null && User.IsInRole("seller") && listing.Product.Seller.UserId == UserId
            && !SellerBundleStock.IsBundle(listing.Product)) return NotFound();
        if (listing is null) return NotFound();
        await LoadBundlePhotosAsync([listing.Product], HttpContext.RequestAborted);
        ViewBag.AvailableUnits = (await Commerce.AvailableUnitsAsync(db, [listing]))[listing.ListingId];
        ViewBag.Saved = User.IsInRole("buyer")
            ? await db.Favorites.AnyAsync(f => f.UserId == UserId && f.ListingId == id)
            : ReadGuestFavorites(HttpContext.Session).Contains(id);
        ViewBag.Reviews = await db.Reviews.Include(r => r.Reviewer)
            .Where(r => r.ApprovalStatus == "approved" && r.OrderItem.Listing.ProductId == listing.ProductId)
            .OrderByDescending(r => r.CreatedAt).Take(30).ToListAsync();
        return View(listing);
    }

    public async Task<IActionResult> ProductPhoto(long id)
    {
        var visible = await Commerce.Available(db).AnyAsync(l => l.ProductId == id);
        if (!visible && User.Identity?.IsAuthenticated == true)
            visible = User.IsInRole("admin") || User.IsInRole("seller")
                && await db.Products.AnyAsync(p => p.ProductId == id && p.Seller.UserId == UserId);
        if (!visible) visible = await CanViewBundleComponentPhoto(id);
        if (!visible) return NotFound();

        var photo = await db.ListingPhotos.AsNoTracking().SingleOrDefaultAsync(p => p.ProductId == id);
        if (photo is null)
        {
            var product = await db.Products.AsNoTracking().SingleOrDefaultAsync(p => p.ProductId == id);
            var demoImage = product is null ? null : ProductPresentation.DemoImage(product);
            return demoImage is null ? NotFound() : Redirect(demoImage);
        }
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(photo.Content, photo.ContentType);
    }

    private async Task<bool> CanViewBundleComponentPhoto(long productId)
    {
        // A component may have no separately available stock after it is reserved in a bundle.
        // Its original photo is still part of that public offer or the buyer's purchased bundle.
        var drafts = await db.SellerBundleDrafts.AsNoTracking()
            .Where(d => (d.ProductId == productId || d.ComplementProductId == productId)
                && (d.Status == "submitted" || d.Status == "sold")
                && d.Product.SellerId == d.SellerId && d.ComplementProduct.SellerId == d.SellerId)
            .Select(d => new { d.BundleDraftId, d.SellerId }).ToListAsync(HttpContext.RequestAborted);
        if (drafts.Count == 0) return false;
        var sellerId = drafts[0].SellerId;
        var skus = drafts.Select(d => SellerBundleStock.Sku(d.BundleDraftId)).ToArray();
        if (await Commerce.Available(db).AnyAsync(l => l.Product.SellerId == sellerId
            && skus.Contains(l.Product.Sku!), HttpContext.RequestAborted)) return true;
        return User.Identity?.IsAuthenticated == true
            && await db.OrderItems.AnyAsync(i => i.Order.BuyerId == UserId
                && i.Listing.Product.SellerId == sellerId && skus.Contains(i.Listing.Product.Sku!),
                HttpContext.RequestAborted);
    }

    public async Task<IActionResult> Favorites()
    {
        var listingIds = User.IsInRole("buyer")
            ? await db.Favorites.Where(f => f.UserId == UserId).Select(f => f.ListingId).ToArrayAsync()
            : ReadGuestFavorites(HttpContext.Session).ToArray();
        var listings = listingIds.Length == 0
            ? new List<Listing>()
            : await Commerce.Available(db).Where(l => listingIds.Contains(l.ListingId))
                .OrderByDescending(l => l.PublishedAt).ThenBy(l => l.ListingId).ToListAsync();
        var units = await Commerce.AvailableUnitsAsync(db, listings);
        await LoadBundlePhotosAsync(listings.Select(l => l.Product), HttpContext.RequestAborted);
        return View(listings.Select(l => new MarketCard(l, units[l.ListingId], null)).ToList());
    }

    [HttpPost]
    public async Task<IActionResult> Favorite(long id, bool remove, string? returnUrl)
    {
        var available = id > 0 && await Commerce.Available(db).AnyAsync(l => l.ListingId == id);
        if (!available)
        {
            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                return NotFound(new { success = false });
            return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction(nameof(Index));
        }

        bool isFavorite;
        int favoritesCount;
        if (User.IsInRole("buyer"))
        {
            await using var transaction = await Commerce.Lock(db);
            var item = await db.Favorites.SingleOrDefaultAsync(f => f.UserId == UserId && f.ListingId == id);
            if (remove && item is not null) db.Favorites.Remove(item);
            if (!remove && item is null) db.Favorites.Add(new() { UserId = UserId, ListingId = id });
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            isFavorite = !remove;
            favoritesCount = await db.Favorites.CountAsync(f => f.UserId == UserId);
        }
        else
        {
            var favorites = ReadGuestFavorites(HttpContext.Session);
            if (remove) favorites.Remove(id);
            else if (!favorites.Contains(id)) favorites.Add(id);
            WriteGuestFavorites(HttpContext.Session, favorites);
            isFavorite = !remove;
            favoritesCount = favorites.Count;
        }

        if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            return Json(new { success = true, isFavorite, favoritesCount });
        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction(nameof(Favorites));
    }

    internal static async Task ImportGuestFavoritesAsync(StockMindDb db, ISession session, long userId,
        CancellationToken cancellationToken = default)
    {
        var guestIds = ReadGuestFavorites(session);
        if (guestIds.Count == 0) return;

        await using var transaction = await Commerce.Lock(db);
        var availableIds = await Commerce.Available(db).Where(listing => guestIds.Contains(listing.ListingId))
            .Select(listing => listing.ListingId).ToListAsync(cancellationToken);
        var existingIds = await db.Favorites.Where(favorite => favorite.UserId == userId && availableIds.Contains(favorite.ListingId))
            .Select(favorite => favorite.ListingId).ToListAsync(cancellationToken);
        var existing = existingIds.ToHashSet();
        foreach (var listingId in availableIds.Where(listingId => !existing.Contains(listingId)))
            db.Favorites.Add(new() { UserId = userId, ListingId = listingId });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync();
        session.Remove(GuestFavoritesSessionKey);
    }

    public static int GuestFavoritesCount(ISession session) => ReadGuestFavorites(session).Count;

    private static List<long> ReadGuestFavorites(ISession session)
    {
        try
        {
            return (JsonSerializer.Deserialize<List<long>>(session.GetString(GuestFavoritesSessionKey) ?? "[]") ?? [])
                .Where(id => id > 0).Distinct().Take(500).ToList();
        }
        catch (JsonException) { return []; }
    }

    private static void WriteGuestFavorites(ISession session, List<long> listingIds)
    {
        var favorites = listingIds.Where(id => id > 0).Distinct().Take(500).ToArray();
        if (favorites.Length == 0) session.Remove(GuestFavoritesSessionKey);
        else session.SetString(GuestFavoritesSessionKey, JsonSerializer.Serialize(favorites));
    }
}



