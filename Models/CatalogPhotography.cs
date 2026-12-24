namespace StockMind.Models;

public static class CatalogPhotography
{
    private static readonly Dictionary<string, (string First, string Second, string FirstImage, string SecondImage)> Products = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Clothing"] = ("Printed Crew Neck T-Shirt", "White Crew Neck T-Shirt", "/catalog/photography/clothing-1.jpg", "/catalog/photography/clothing-2.webp"),
        ["Accessories"] = ("Bracelet and Ring Collection", "Gold-Tone Jewelry Collection", "/catalog/photography/accessories-1.jpg", "/catalog/photography/accessories-2.jpg"),
        ["Electronics"] = ("Black Over-Ear Headphones", "Silver Wired Headphones", "/catalog/photography/electronics-1.jpg", "/catalog/photography/electronics-2.jpg"),
        ["Groceries"] = ("Culinary Olive Oil", "Olive Oil for Dressings", "/catalog/photography/groceries-1.jpg", "/catalog/photography/groceries-2.jpg"),
        ["Home & Kitchen"] = ("Ceramic Coffee Mug", "White Ceramic Mug", "/catalog/photography/homekitchen-1.jpg", "/catalog/photography/homekitchen-2.jpg"),
        ["Office Supplies"] = ("Daily Planner Notebook", "Everyday Notebook", "/catalog/photography/officesupplies-1.jpg", "/catalog/photography/officesupplies-2.jpg"),
        ["Beauty & Personal Care"] = ("Daily Sunscreen Spray", "Sunscreen Spray and Box", "/catalog/photography/beautypersonalcare-1.jpg", "/catalog/photography/beautypersonalcare-2.jpg"),
        ["Sports & Outdoors"] = ("Black Sports Water Bottle", "Reusable Black Water Bottle", "/catalog/photography/sportsoutdoors-1.jpg", "/catalog/photography/sportsoutdoors-2.jpg"),
        ["Kids & Baby"] = ("Children's Denim Shirt", "Children's White Shirt", "/catalog/photography/kidsbaby-1.jpg", "/catalog/photography/kidsbaby-2.jpg"),
        ["Toys"] = ("Wooden Chess Pieces", "Colorful Wooden Play Blocks", "/catalog/photography/toys-1.jpg", "/catalog/photography/toys-2.jpg"),
        ["Automotive"] = ("Classic Car Steering Wheel", "Driving Steering Wheel", "/catalog/photography/automotive-1.jpg", "/catalog/photography/automotive-2.jpg"),
        ["Pet Supplies"] = ("Red and Black Pet Collar", "Paw Print Pet Collar", "/catalog/photography/petsupplies-1.jpg", "/catalog/photography/petsupplies-2.jpg"),
        ["Customization"] = ("Canvas Tote Bag", "Everyday Canvas Tote", "/catalog/photography/customization-1.jpg", "/catalog/photography/customization-2.jpg"),
        ["Women"] = ("Women's Occasion Dress", "Red Occasion Dress", "/catalog/photography/women-1.jpg", "/catalog/photography/women-2.jpg"),
        ["Men"] = ("Men's Printed T-Shirt", "Men's White T-Shirt", "/catalog/photography/men-1.jpg", "/catalog/photography/men-2.webp"),
        ["Curve & Plus Size"] = ("Purple Occasion Dress", "Purple Party Dress", "/catalog/photography/curveplussize-1.jpg", "/catalog/photography/curveplussize-2.jpg"),
        ["Autumn & Winter"] = ("Winter Coat", "Long Winter Coat", "/catalog/photography/autumnwinter-1.jpg", "/catalog/photography/autumnwinter-2.jpg"),
        ["Sleepwear & Underwear"] = ("Cream Pajama Set", "Floral Pajama Set", "/catalog/photography/sleepwearunderwear-1.jpg", "/catalog/photography/sleepwearunderwear-2.jpg"),
        ["Tops"] = ("White Blouse", "Brown V-Neck Top", "/catalog/photography/tops-1.jpg", "/catalog/photography/tops-2.webp"),
        ["Dresses"] = ("White Occasion Gown", "Red Evening Dress", "/catalog/photography/dresses-1.jpg", "/catalog/photography/dresses-2.jpg"),
        ["Denim"] = ("Classic Blue Denim Jeans", "Casual Blue Denim Jeans", "/catalog/photography/denim-1.jpg", "/catalog/photography/denim-2.jpg"),
        ["Knitwear"] = ("Brown V-Neck Sweater", "Layered Brown Knit Sweater", "/catalog/photography/knitwear-1.webp", "/catalog/photography/knitwear-2.webp"),
        ["Women's Sleepwear"] = ("Women's Cream Pajama Set", "Women's Floral Pajama Set", "/catalog/photography/womenssleepwear-1.jpg", "/catalog/photography/womenssleepwear-2.jpg"),
        ["Matching Sets"] = ("Brown Knit and Striped Shorts Outfit", "Coordinated Knit and Shorts Outfit", "/catalog/photography/matchingsets-1.webp", "/catalog/photography/matchingsets-2.webp"),
        ["Jumpsuits & Bodysuits"] = ("Leaf Print Jumpsuit", "Printed Jumpsuit", "/catalog/photography/jumpsuitsbodysuits-1.jpg", "/catalog/photography/jumpsuitsbodysuits-2.jpg"),
        ["Outerwear & Suits"] = ("Classic Tailored Suit", "Longline Blazer", "/catalog/photography/outerwearsuits-1.jpg", "/catalog/photography/outerwearsuits-2.jpg"),
        ["Children"] = ("Children's Top and Shorts Set", "Children's Patterned Outfit", "/catalog/photography/children-1.jpg", "/catalog/photography/children-2.jpg"),
        ["Girls"] = ("Floral Girls Dress", "Pink Embroidered Girls Dress", "/catalog/photography/girls-1.jpg", "/catalog/photography/girls-2.jpg"),
        ["Toddler Girls"] = ("Red and White Toddler Dress", "Teal Toddler Dress", "/catalog/photography/toddlergirls-1.jpg", "/catalog/photography/toddlergirls-2.jpg"),
        ["Baby & Maternity"] = ("Baby Clothing Collection", "Soft Baby Outfit Collection", "/catalog/photography/babymaternity-1.jpg", "/catalog/photography/babymaternity-2.jpg"),
        ["Jewelry"] = ("Blue Pendant Necklace", "Medallion Pendant Necklace", "/catalog/photography/jewelry-1.jpg", "/catalog/photography/jewelry-2.jpg"),
        ["Shoes"] = ("White and Black Sneakers", "White Casual Sneakers", "/catalog/photography/shoes-1.jpg", "/catalog/photography/shoes-2.jpg"),
        ["Bags & Luggage"] = ("Classic Crossbody Handbag", "Travel Handbag", "/catalog/photography/bagsluggage-1.jpg", "/catalog/photography/bagsluggage-2.jpg"),
        ["Home Textiles"] = ("Striped Decorative Cushion", "Blue Decorative Cushions", "/catalog/photography/hometextiles-1.jpg", "/catalog/photography/hometextiles-2.jpg"),
        ["Tools & Home Improvement"] = ("Grey Adjustable Desk Lamp", "Office Desk Lamp", "/catalog/photography/toolshomeimprovement-1.webp", "/catalog/photography/toolshomeimprovement-2.jpg"),
        ["Home Appliances"] = ("Black Electric Kettle", "Black Kitchen Kettle", "/catalog/photography/homeappliances-1.jpg", "/catalog/photography/homeappliances-2.jpg"),
        ["Phones & Accessories"] = ("Clear Protective Phone Case", "Transparent Phone Case", "/catalog/photography/phonesaccessories-1.jpg", "/catalog/photography/phonesaccessories-2.jpg"),
        ["Nail Care"] = ("Classic Nail Polish", "Lavender Nail Polish", "/catalog/photography/nailcare-1.jpg", "/catalog/photography/nailcare-2.jpg"),
        ["Makeup"] = ("Red Lipstick", "Red Lip Color", "/catalog/photography/makeup-1.jpg", "/catalog/photography/makeup-2.jpg"),
        ["Office & School Supplies"] = ("Study Notebook with Pen", "Spiral School Notebook", "/catalog/photography/officeschoolsupplies-1.jpg", "/catalog/photography/officeschoolsupplies-2.jpg"),
    };

    public static string? Image(string category, int variant = 1) => Products.TryGetValue(category, out var item)
        ? (variant == 2 ? item.SecondImage : item.FirstImage) : null;

    public static string? Name(string category, int variant) => Products.TryGetValue(category, out var item)
        ? (variant == 2 ? item.Second : item.First) : null;

    public static string Description(string name, string category) => category switch
    {
        "Automotive" => $"{name}. Check vehicle compatibility and fitting details with the seller before ordering.",
        "Phones & Accessories" => $"{name}. Check your phone model with the seller to choose the correct fit.",
        "Beauty & Personal Care" or "Makeup" or "Nail Care" => $"{name}. Ask the seller for the available shade, size and ingredient information.",
        "Groceries" => $"{name} for everyday cooking and dressings. Ask the seller for the bottle size and product details.",
        _ => $"{name} in the style pictured. Ask the seller about available sizes, dimensions and colors before ordering."
    };
}
