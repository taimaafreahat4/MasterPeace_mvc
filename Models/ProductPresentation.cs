using StockMind.Controllers;
using StockMind.Models.Database;

namespace StockMind.Models;

public static class ProductPresentation
{
    public static string Image(Product product)
    {
        var image = product.ProductImages.FirstOrDefault(item => item.IsPrimary)?.ImageUrl;
        if (!string.IsNullOrWhiteSpace(image)
            && (SellerController.SafeImage(image) || image == SellerController.PhotoUrl(product.ProductId))
            && !image.StartsWith("https://example.com/", StringComparison.OrdinalIgnoreCase))
        {
            return image;
        }

        return CatalogImage(product);
    }

    private static string CatalogImage(Product product)
    {
        var name = product.ProductName.Trim().ToLowerInvariant();
        var category = product.Category?.CategoryName.Trim().ToLowerInvariant() ?? "";

        // Use product-specific photos for the seeded marketplace listings. Seller uploads
        // above always take precedence, while these keep older records from showing a box icon.
        if (name.Contains("wireless mouse")) return Photo("1527814050087-3793815479db");
        if (name.Contains("usb-c cable") || name.Contains("usb cable")) return Photo("1595756630452-736bc8ef3693");
        if (name.Contains("bluetooth speaker")) return Photo("1549400854-b4300f444934");
        if (name.Contains("power bank")) return Photo("1601898532138-9f145a2ad69e");
        if (name.Contains("keyboard")) return Photo("1511072303409-7e8ddb93a0a5");
        if (name.Contains("led desk lamp") || name.Contains("led bulb")) return Photo("1507473885765-e6ed057f782c");
        if (name.Contains("ceramic mug")) return Photo("1516646227334-6102731f3c25");
        if (name.Contains("storage box") || name.Contains("storage organizer")) return Photo("1771848194068-169d817a1d6f");
        if (name.Contains("cotton t-shirt") || name.Contains("classic t-shirt")) return Photo("1778186495108-d8847d2cbaef");
        if (name.Contains("denim jacket")) return Photo("1654468087954-b6da0c45f9a8");
        if (name.Contains("canvas tote") || name.Contains("tote bag")) return Photo("1790427663698-4bc15e928515");
        if (name.Contains("phone stand") || name.Contains("phone holder")) return Photo("1698314440355-eaf5ff14899c");
        if (name.Contains("water bottle")) return Photo("1572014788455-fdd2bc0e9e51");
        if (name.Contains("notebook") || name.Contains("a5")) return Photo("1632965053719-ef245122de92");
        if (name.Contains("olive oil")) return Photo("1759749597884-097d3dd6e3ed");

        // Real local product photography for any uncatalogued item, selected by category.
        if (category.Contains("cloth") || category.Contains("fashion")) return "/github-assets/Images/clothes/G74258s.webp";
        if (category.Contains("electronic") || category.Contains("accessor")) return "/github-assets/Images/electronic/p1.jpg";
        if (category.Contains("cosmetic") || category.Contains("beauty")) return "/github-assets/Images/cosmatics/p1.png";
        if (category.Contains("home") || category.Contains("kitchen")) return "/github-assets/Images/home/m2.avif";
        if (category.Contains("office") || category.Contains("book")) return Photo("1632965053719-ef245122de92");
        if (category.Contains("grocer") || category.Contains("food")) return Photo("1759749597884-097d3dd6e3ed");
        return "/github-assets/catalog/face-cream.png";
    }

    private static string Photo(string id) => $"https://images.unsplash.com/photo-{id}?auto=format&fit=crop&w=800&q=85";
}
