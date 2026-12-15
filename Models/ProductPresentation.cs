using StockMind.Controllers;
using StockMind.Models.Database;

namespace StockMind.Models;

public static class ProductPresentation
{
    private sealed record DemoProduct(string Photo, string Description);

    // Product photography for the seeded demo catalog. Saved seller photos take priority.
    private static readonly Dictionary<string, DemoProduct> DemoProducts = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Wireless Mouse"] = new("wireless-mouse", "A compact wireless mouse for everyday browsing and office work without a cable across your desk."),
        ["USB-C Cable 1m"] = new("usb-c-cable", "A one-metre USB-C cable for compatible devices at a desk or bedside."),
        ["Bluetooth Speaker"] = new("bluetooth-speaker", "A wireless Bluetooth speaker for listening to music or podcasts from a compatible phone or tablet."),
        ["LED Desk Lamp"] = new("desk-lamp", "An LED desk lamp for lighting a reading area, study space or work surface."),
        ["Ceramic Mug"] = new("ceramic-mug", "A ceramic mug with a handle for serving coffee, tea and other hot drinks."),
        ["Storage Box"] = new("storage-box", "A storage box for keeping household items or work supplies together on a shelf or in a cupboard."),
        ["Cotton T-Shirt"] = new("cotton-tshirt", "A cotton T-shirt with a classic crew neckline for everyday wear and layering."),
        ["Denim Jacket"] = new("denim-jacket", "A classic denim jacket with a button front for layering over a T-shirt or a light sweater."),
        ["Canvas Tote Bag"] = new("canvas-tote", "A canvas carryall for shopping, books and everyday essentials."),
        ["Phone Stand"] = new("phone-stand", "A stand for propping up a phone during a call or while viewing the screen at a desk."),
        ["Power Bank 10000mAh"] = new("power-bank", "A portable 10,000 mAh power bank for charging compatible devices away from an outlet."),
        ["Notebook A5"] = new("notebook", "An A5 notebook sized for everyday notes, lists and planning."),
        ["Olive Oil 500ml"] = new("olive-oil", "A 500 mL bottle of olive oil for everyday cooking, dressings and dips."),
        ["Reusable Water Bottle"] = new("water-bottle", "A refillable water bottle for carrying drinks during a commute or at work."),
        ["Keyboard"] = new("keyboard", "A desktop keyboard for everyday typing, emails and office work.")
    };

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

    public static string? DemoImage(Product product)
    {
        var demo = FindDemoProduct(product);
        return demo is null ? null : $"/catalog/demo/{demo.Photo}.webp";
    }

    public static string? Description(Product product)
    {
        var description = product.Description?.Trim();
        var demo = FindDemoProduct(product);
        return demo is not null && (string.IsNullOrEmpty(description) || description.StartsWith("Demo product: ", StringComparison.Ordinal))
            ? demo.Description
            : description;
    }

    private static DemoProduct? FindDemoProduct(Product product)
    {
        if (product.Sku is not { } sku || (!sku.StartsWith("DEMO-SKU-", StringComparison.OrdinalIgnoreCase)
            && !sku.StartsWith("SM-DEMO-", StringComparison.OrdinalIgnoreCase)))
            return null;

        return DemoProducts.GetValueOrDefault(product.ProductName.Trim());
    }
}
