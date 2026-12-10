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
        return SavedImage(product.ProductId, image) ?? DemoImage(product);
    }

    public static string? SavedImage(long productId, string? image)
    {
        if (image == SellerController.PhotoUrl(productId)) return image;
        return !string.IsNullOrWhiteSpace(image)
            && SellerController.SafeImage(image)
            && !image.StartsWith("https://example.com/", StringComparison.OrdinalIgnoreCase)
                ? image
                : null;
    }

    /// <summary>
    /// Real online product photos for the built-in demo catalog only.
    /// Seller uploads remain the source of truth for real marketplace products.
    /// </summary>
    public static string? DemoImage(Product product)
    {
        if (product.Sku?.StartsWith("SM-DEMO-", StringComparison.OrdinalIgnoreCase) != true)
            return null;

        var name = product.ProductName.Trim().ToLowerInvariant();
        var photoId = name switch
        {
            var value when value.Contains("wireless mouse") => "1707592691247-5c3a1c7ba0e3",
            var value when value.Contains("usb-c cable") || value.Contains("usb cable") => "1660820936305-3e8df25adf0d",
            var value when value.Contains("bluetooth speaker") => "1598034989845-48532781987e",
            var value when value.Contains("power bank") => "1601898532138-9f145a2ad69e",
            var value when value.Contains("keyboard") => "1587829741301-dc798b83add3",
            var value when value.Contains("desk lamp") || value.Contains("led lamp") => "1507473885765-e6ed057f782c",
            var value when value.Contains("ceramic mug") || value.Contains("mug") => "1514228742587-6b1558fcca3d",
            var value when value.Contains("storage box") || value.Contains("organizer") => "1771848194068-169d817a1d6f",
            var value when value.Contains("t-shirt") || value.Contains("tshirt") => "1521572163474-6864f9cf17ab",
            var value when value.Contains("denim jacket") => "1654468087954-b6da0c45f9a8",
            var value when value.Contains("canvas tote") || value.Contains("tote bag") => "1790427663698-4bc15e928515",
            var value when value.Contains("phone stand") || value.Contains("phone holder") => "1698314440355-eaf5ff14899c",
            var value when value.Contains("water bottle") => "1572014788455-fdd2bc0e9e51",
            var value when value.Contains("notebook") => "1632965053719-ef245122de92",
            var value when value.Contains("olive oil") => "1759749597884-097d3dd6e3ed",
            _ => null
        };

        return photoId is null
            ? null
            : $"https://images.unsplash.com/photo-{photoId}?auto=format&fit=crop&w=900&q=85";
    }
}
