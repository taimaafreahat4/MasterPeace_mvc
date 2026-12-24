namespace StockMind.Models;

public sealed record CatalogDepartment(string Name, string Arabic, string? Parent, string Art,
    string First, string Second, decimal Price);

public static class MarketplaceCatalog
{
    public const string DemoPrefix = "SM-DISCOVER-DEMO-";
    public static readonly CatalogDepartment[] Departments =
    [
        new("Clothing", "الملابس", null, "shirt", "Everyday Cotton T-Shirt", "Relaxed Cotton Shirt", 12),
        new("Accessories", "الإكسسوارات", null, "jewelry", "Gold-Tone Bracelet Set", "Silver-Tone Bracelet Set", 9),
        new("Electronics", "الإلكترونيات", null, "headphones", "Wireless Over-Ear Headphones", "Compact Bluetooth Headphones", 24),
        new("Groceries", "البقالة", null, "bottle", "Olive Oil Bottle 500ml", "Extra Virgin Olive Oil 500ml", 7),
        new("Home & Kitchen", "المنزل والمعيشة", null, "mug", "Ceramic Coffee Mug", "Glazed Tea Mug", 6),
        new("Office Supplies", "اللوازم المكتبية", null, "notebook", "Daily Planner Notebook", "Hardcover Journal", 5),
        new("Beauty & Personal Care", "الجمال والصحة", null, "beauty", "Everyday Face Cream", "Moisturizing Face Cream", 10),
        new("Sports & Outdoors", "الرياضة والأنشطة الخارجية", null, "bottle", "Reusable Sports Water Bottle", "Outdoor Travel Water Bottle", 8),
        new("Kids & Baby", "الأطفال والرضع", null, "shirt", "Kids Cotton T-Shirt", "Kids Everyday T-Shirt", 9),
        new("Toys", "الألعاب", null, "toy", "Wooden Building Blocks", "Colorful Stacking Blocks", 14),
        new("Automotive", "السيارات", null, "car", "Universal Car Phone Holder", "Adjustable Dashboard Phone Holder", 8),
        new("Pet Supplies", "مستلزمات الحيوانات الأليفة", null, "pet", "Adjustable Pet Collar", "Soft Everyday Pet Collar", 5),
        new("Customization", "التخصيص", null, "tote", "Personalizable Canvas Tote", "Custom Initial Canvas Bag", 11),
        new("Women", "نساء", "Clothing", "dress", "Women's Everyday Midi Dress", "Women's Casual Midi Dress", 22),
        new("Men", "رجال", "Clothing", "shirt", "Men's Crew Neck T-Shirt", "Men's Relaxed T-Shirt", 12),
        new("Curve & Plus Size", "مقاسات كبيرة", "Clothing", "dress", "Curve Relaxed Midi Dress", "Plus Size Everyday Dress", 24),
        new("Autumn & Winter", "الخريف والشتاء", "Clothing", "coat", "Warm Winter Coat", "Classic Autumn Coat", 38),
        new("Sleepwear & Underwear", "ملابس النوم والملابس الداخلية", "Clothing", "pajamas", "Soft Cotton Pajama Set", "Comfort Lounge Pajama Set", 17),
        new("Tops", "ملابس علوية", "Clothing", "shirt", "Relaxed Everyday Top", "Classic Short Sleeve Top", 11),
        new("Dresses", "فساتين", "Clothing", "dress", "Elegant Occasion Dress", "Flowing Evening Dress", 32),
        new("Denim", "دينيم", "Clothing", "jeans", "Straight Leg Denim Jeans", "Relaxed Fit Denim Jeans", 23),
        new("Knitwear", "تريكو", "Clothing", "knit", "Soft Knit Sweater", "Classic Ribbed Sweater", 19),
        new("Women's Sleepwear", "ملابس نوم ومنزل نسائية", "Clothing", "pajamas", "Women's Cozy Pajama Set", "Women's Soft Lounge Set", 18),
        new("Matching Sets", "أطقم منسقة", "Clothing", "set", "Coordinated Two-Piece Set", "Everyday Matching Outfit", 28),
        new("Jumpsuits & Bodysuits", "جمبسوت وبوديسوت", "Clothing", "jumpsuit", "Wide Leg Jumpsuit", "Relaxed Everyday Jumpsuit", 27),
        new("Outerwear & Suits", "ملابس خارجية وبدلات", "Clothing", "coat", "Tailored Longline Blazer", "Classic Everyday Blazer", 34),
        new("Children", "أطفال", "Kids & Baby", "shirt", "Children's Everyday Cotton Top", "Children's Colorblock T-Shirt", 8),
        new("Girls", "ملابس فتاة صغيرة", "Kids & Baby", "dress", "Girls' Party Dress", "Girls' Everyday Dress", 16),
        new("Toddler Girls", "ملابس طفلة صغيرة", "Kids & Baby", "dress", "Toddler Cotton Dress", "Toddler Soft Play Dress", 12),
        new("Baby & Maternity", "الرضع والأمومة", "Kids & Baby", "baby", "Baby Cotton Bodysuit", "Baby Soft Everyday Bodysuit", 9),
        new("Jewelry", "مجوهرات", "Accessories", "jewelry", "Layered Gold-Tone Necklace", "Silver-Tone Occasion Necklace", 15),
        new("Shoes", "أحذية", "Accessories", "shoe", "Everyday Low-Top Sneakers", "Comfort Casual Sneakers", 25),
        new("Bags & Luggage", "حقائب وأمتعة", "Accessories", "bag", "Everyday Crossbody Handbag", "Classic Shoulder Handbag", 21),
        new("Home Textiles", "المنسوجات المنزلية", "Home & Kitchen", "pillow", "Decorative Cushion Cover", "Soft Living Room Cushion Cover", 7),
        new("Tools & Home Improvement", "الأدوات وتحسينات المنزل", "Home & Kitchen", "lamp", "Adjustable Reading Lamp", "Compact Study Desk Lamp", 18),
        new("Home Appliances", "أجهزة المنزل", "Home & Kitchen", "kettle", "Electric Water Kettle", "Compact Kitchen Kettle", 23),
        new("Phones & Accessories", "الهواتف الخلوية والإكسسوارات", "Electronics", "phone", "Protective Smartphone Case", "Minimal Smartphone Case", 6),
        new("Nail Care", "العناية بالأظافر واليدين والقدمين", "Beauty & Personal Care", "nails", "Press-On Nail Set", "Everyday Manicure Nail Set", 5),
        new("Makeup", "مكياج", "Beauty & Personal Care", "makeup", "Everyday Lip Color", "Soft Matte Lip Color", 7),
        new("Office & School Supplies", "اللوازم المكتبية والمدرسية", "Office Supplies", "notebook", "School Study Notebook", "Spiral Lecture Notebook", 4)
    ];

    public static CatalogDepartment? Find(string name) => Departments.FirstOrDefault(d => d.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    public static string? Image(string name) => CatalogPhotography.Image(name);
}
