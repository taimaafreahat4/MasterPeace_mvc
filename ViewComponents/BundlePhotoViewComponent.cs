using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StockMind.Data;
using StockMind.Models;
using StockMind.Models.Database;

namespace StockMind.ViewComponents;

// Resolve photos against the original products: uploaded photo URLs contain their product IDs.
public sealed class BundlePhotoViewComponent(StockMindDb db) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync(Product product, bool eager = false)
    {
        (string Name, string? Url)[]? pair = null;
        if (ViewData["BundlePhotos"] is Dictionary<(long, string), (string Name, string? Url)[]> photos)
            pair = photos.GetValueOrDefault((product.SellerId, product.Sku ?? ""));

        if (pair is null && SellerBundleStock.IsBundle(product)
            && long.TryParse(product.Sku!.AsSpan(SellerBundleStock.SkuPrefix.Length),
                NumberStyles.None, CultureInfo.InvariantCulture, out var draftId))
        {
            var key = (typeof(BundlePhotoViewComponent), product.SellerId, draftId);
            if (HttpContext.Items.TryGetValue(key, out var cached))
                pair = cached as (string Name, string? Url)[];
            else
            {
                var draft = await db.SellerBundleDrafts.AsNoTracking()
                    .Include(d => d.Product.ProductImages).Include(d => d.ComplementProduct.ProductImages)
                    .SingleOrDefaultAsync(d => d.BundleDraftId == draftId && d.SellerId == product.SellerId
                        && d.Product.SellerId == d.SellerId && d.ComplementProduct.SellerId == d.SellerId,
                        HttpContext.RequestAborted);
                if (draft is not null)
                    pair = [
                        (draft.Product.ProductName, ProductPresentation.Image(draft.Product)),
                        (draft.ComplementProduct.ProductName, ProductPresentation.Image(draft.ComplementProduct))
                    ];
                HttpContext.Items[key] = pair;
            }
        }

        pair ??= [(product.ProductName, null)];
        return View(new BundlePhotoViewModel(pair.Select(item => new BundlePhotoItem(item.Name, item.Url)).ToArray(), eager));
    }
}
