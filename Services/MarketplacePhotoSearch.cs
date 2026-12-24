using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using SkiaSharp;
using StockMind.Models;
using StockMind.Models.Database;

namespace StockMind.Services;

internal sealed record MarketPhotoResults(long[] Products);

public sealed partial class CustomerAIService
{
    internal async Task<MarketPhotoResults> SearchMarketPhotoAsync(IQueryable<Listing> listings, IFormFile file,
        IMemoryCache cache, CancellationToken ct)
    {
        var upload = await storage.ReadUploadAsync(file, ct);
        var reference = PhotoFingerprint.Create(upload.Bytes)
            ?? throw new InvalidOperationException("Choose a readable JPG, PNG or WebP photo up to 20 megapixels.");
        var images = await listings.Select(l => new
        {
            l.ProductId, l.Product.CategoryId,
            Url = l.Product.ProductImages.OrderByDescending(i => i.IsPrimary).ThenBy(i => i.SortOrder)
                .Select(i => i.ImageUrl).FirstOrDefault()
        }).Distinct().ToListAsync(ct);

        // Compare only primary photos of visible products. Keep small descriptors, never the user's photo.
        var scores = new Dictionary<long, double>();
        var storedIds = new List<long>();
        foreach (var item in images)
        {
            ct.ThrowIfCancellationRequested();
            if (item.Url is null || item.Url.StartsWith("/Market/ProductPhoto/", StringComparison.OrdinalIgnoreCase))
            {
                storedIds.Add(item.ProductId);
                continue;
            }
            if (!item.Url.StartsWith("/catalog/", StringComparison.OrdinalIgnoreCase)) continue;
            var key = "catalog-photo:" + item.Url;
            if (!cache.TryGetValue(key, out PhotoFingerprint? descriptor))
            {
                var bytes = await products.ReadLocalPhotoAsync(item.Url, ct, 5 * 1024 * 1024);
                if (bytes is null) continue;
                descriptor = PhotoFingerprint.Create(bytes);
                if (descriptor is not null) cache.Set(key, descriptor, TimeSpan.FromMinutes(10));
            }
            if (descriptor is not null) scores[item.ProductId] = reference.Distance(descriptor);
        }
        foreach (var batch in storedIds.Chunk(6))
        {
            var photos = await db.ListingPhotos.AsNoTracking().Where(p => batch.Contains(p.ProductId)
                && p.Content.Length <= 5 * 1024 * 1024).Select(p => new { p.ProductId, p.Content }).ToListAsync(ct);
            foreach (var photo in photos)
            {
                ct.ThrowIfCancellationRequested();
                if (PhotoFingerprint.Create(photo.Content) is { } descriptor)
                    scores[photo.ProductId] = reference.Distance(descriptor);
            }
        }
        var ranked = scores.OrderBy(x => x.Value).ToArray();
        var ids = ranked.Where(x => x.Value < .06).Select(x => x.Key).ToList();
        if (ids.Count == 0 && settings.Enabled && settings.VisualSearch.Enabled && chat.IsConfigured)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            try
            {
                const string question = "Find the same item or close alternatives, prioritizing product type, shape, pattern and color.";
                var photo = $"data:{upload.MimeType};base64,{Convert.ToBase64String(upload.Bytes)}";
                var categories = await products.CategoriesAsync(timeout.Token);
                var visual = await AnalyzeImageAsync(question, photo, categories, false, timeout.Token);
                var cards = await products.SearchAsync(question, visual, photo, categories, null, 8, timeout.Token);
                var visible = images.Select(i => i.ProductId).ToHashSet();
                ids.AddRange(cards.Where(c => visible.Contains(c.ProductId)).Select(c => c.ProductId));
            }
            catch (Exception ex) when (!ct.IsCancellationRequested &&
                ex is HttpRequestException or InvalidOperationException or OperationCanceledException or System.Text.Json.JsonException)
            {
                // The local photo comparison is also available when the visual provider is offline.
            }
        }
        // A near-duplicate is a strong anchor for the product type. A white backdrop alone isn't.
        var anchors = ids.ToHashSet();
        var related = images.Where(i => anchors.Contains(i.ProductId)).Select(i => i.CategoryId).ToHashSet();
        if (related.Count > 0)
        {
            var peers = images.Where(i => related.Contains(i.CategoryId)).Select(i => i.ProductId).ToHashSet();
            ids.AddRange(ranked.Where(x => peers.Contains(x.Key)).Select(x => x.Key));
        }
        else if (ids.Count == 0)
        {
            ids.AddRange(ranked.Where(x => x.Value <= .27).Take(6).Select(x => x.Key));
        }
        return new(ids.Distinct().Take(12).ToArray());
    }
}

internal sealed record PhotoFingerprint(byte[] Grid, float[] Colors)
{
    internal static PhotoFingerprint? Create(byte[] bytes)
    {
        if (!ProductPhotoEnhancer.HasSafeDimensions(bytes)) return null;
        using var source = SKBitmap.Decode(bytes);
        using var small = source?.Resize(new SKImageInfo(24, 24), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        if (small is null) return null;
        var grid = new byte[24 * 24 * 3];
        var colors = new float[64];
        var index = 0;
        for (var y = 0; y < 24; y++)
        for (var x = 0; x < 24; x++)
        {
            var pixel = small.GetPixel(x, y);
            byte OnWhite(byte channel) => (byte)(255 - (255 - channel) * pixel.Alpha / 255);
            var red = grid[index++] = OnWhite(pixel.Red);
            var green = grid[index++] = OnWhite(pixel.Green);
            var blue = grid[index++] = OnWhite(pixel.Blue);
            colors[(red >> 6) * 16 + (green >> 6) * 4 + (blue >> 6)] += 1f / (24 * 24);
        }
        return new(grid, colors);
    }

    internal double Distance(PhotoFingerprint other)
    {
        var pixels = 0;
        var gradients = 0;
        for (var i = 0; i < Grid.Length; i++)
        {
            pixels += Math.Abs(Grid[i] - other.Grid[i]);
            if (i % 72 >= 3)
                gradients += Math.Abs((Grid[i] - Grid[i - 3]) - (other.Grid[i] - other.Grid[i - 3]));
        }
        var histogram = 0d;
        for (var i = 0; i < Colors.Length; i++) histogram += Math.Abs(Colors[i] - other.Colors[i]);
        return .55 * pixels / (Grid.Length * 255) + .25 * gradients / (Grid.Length * 100) + .20 * histogram / 2;
    }
}
