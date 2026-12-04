using StockMind.Controllers;
using StockMind.Models.Database;

namespace StockMind.Models;

public static class ProductPresentation
{
    /// <summary>
    /// Uses the primary image value saved for this product in ProductImages.
    /// Uploaded seller photos use ListingPhotos; products without a saved image
    /// use the shared placeholder instead of an invented category photo.
    /// </summary>
    public static string? Image(Product product)
    {
        var image = product.ProductImages.FirstOrDefault(item => item.IsPrimary)?.ImageUrl;
        if (image == SellerController.PhotoUrl(product.ProductId)) return image;
        return !string.IsNullOrWhiteSpace(image)
            && SellerController.SafeImage(image)
            && !image.StartsWith("https://example.com/", StringComparison.OrdinalIgnoreCase)
                ? image
                : null;
    }
}
