# Expanded demonstration marketplace

40 categories; two approved listings per category (80 listings).

The catalog belongs to StockMind Demo Store. Every product is identified by the SM-DISCOVER-DEMO- SKU prefix and uses a local sample illustration. No customer orders or sales history are generated. Existing stores and inventory are preserved.

Categories use the existing ParentCategoryId column. Parent marketplace filters and counts include descendants. The storefront directory, home department links, seller product category selection, and Arabic translations use the expanded catalog.

Run once in Development from the project directory (repeat runs insert only missing demo SKUs):

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet run -- seed-marketplace
```

An active admin account is required. Each demo product records approval by that account and a moderation audit entry. The seed command is unavailable in Production.

| Category | Arabic | Parent | Products |
|---|---|---|---|
| Clothing | الملابس | — | Everyday Cotton T-Shirt; Relaxed Cotton Shirt |
| Accessories | الإكسسوارات | — | Gold-Tone Bracelet Set; Silver-Tone Bracelet Set |
| Electronics | الإلكترونيات | — | Wireless Over-Ear Headphones; Compact Bluetooth Headphones |
| Groceries | البقالة | — | Olive Oil Bottle 500ml; Extra Virgin Olive Oil 500ml |
| Home & Kitchen | المنزل والمعيشة | — | Ceramic Coffee Mug; Glazed Tea Mug |
| Office Supplies | اللوازم المكتبية | — | Daily Planner Notebook; Hardcover Journal |
| Beauty & Personal Care | الجمال والصحة | — | Everyday Face Cream; Moisturizing Face Cream |
| Sports & Outdoors | الرياضة والأنشطة الخارجية | — | Reusable Sports Water Bottle; Outdoor Travel Water Bottle |
| Kids & Baby | الأطفال والرضع | — | Kids Cotton T-Shirt; Kids Everyday T-Shirt |
| Toys | الألعاب | — | Wooden Building Blocks; Colorful Stacking Blocks |
| Automotive | السيارات | — | Universal Car Phone Holder; Adjustable Dashboard Phone Holder |
| Pet Supplies | مستلزمات الحيوانات الأليفة | — | Adjustable Pet Collar; Soft Everyday Pet Collar |
| Customization | التخصيص | — | Personalizable Canvas Tote; Custom Initial Canvas Bag |
| Women | نساء | Clothing | Women's Everyday Midi Dress; Women's Casual Midi Dress |
| Men | رجال | Clothing | Men's Crew Neck T-Shirt; Men's Relaxed T-Shirt |
| Curve & Plus Size | مقاسات كبيرة | Clothing | Curve Relaxed Midi Dress; Plus Size Everyday Dress |
| Autumn & Winter | الخريف والشتاء | Clothing | Warm Winter Coat; Classic Autumn Coat |
| Sleepwear & Underwear | ملابس النوم والملابس الداخلية | Clothing | Soft Cotton Pajama Set; Comfort Lounge Pajama Set |
| Tops | ملابس علوية | Clothing | Relaxed Everyday Top; Classic Short Sleeve Top |
| Dresses | فساتين | Clothing | Elegant Occasion Dress; Flowing Evening Dress |
| Denim | دينيم | Clothing | Straight Leg Denim Jeans; Relaxed Fit Denim Jeans |
| Knitwear | تريكو | Clothing | Soft Knit Sweater; Classic Ribbed Sweater |
| Women's Sleepwear | ملابس نوم ومنزل نسائية | Clothing | Women's Cozy Pajama Set; Women's Soft Lounge Set |
| Matching Sets | أطقم منسقة | Clothing | Coordinated Two-Piece Set; Everyday Matching Outfit |
| Jumpsuits & Bodysuits | جمبسوت وبوديسوت | Clothing | Wide Leg Jumpsuit; Relaxed Everyday Jumpsuit |
| Outerwear & Suits | ملابس خارجية وبدلات | Clothing | Tailored Longline Blazer; Classic Everyday Blazer |
| Children | أطفال | Kids & Baby | Children's Everyday Cotton Top; Children's Colorblock T-Shirt |
| Girls | ملابس فتاة صغيرة | Kids & Baby | Girls' Party Dress; Girls' Everyday Dress |
| Toddler Girls | ملابس طفلة صغيرة | Kids & Baby | Toddler Cotton Dress; Toddler Soft Play Dress |
| Baby & Maternity | الرضع والأمومة | Kids & Baby | Baby Cotton Bodysuit; Baby Soft Everyday Bodysuit |
| Jewelry | مجوهرات | Accessories | Layered Gold-Tone Necklace; Silver-Tone Occasion Necklace |
| Shoes | أحذية | Accessories | Everyday Low-Top Sneakers; Comfort Casual Sneakers |
| Bags & Luggage | حقائب وأمتعة | Accessories | Everyday Crossbody Handbag; Classic Shoulder Handbag |
| Home Textiles | المنسوجات المنزلية | Home & Kitchen | Decorative Cushion Cover; Soft Living Room Cushion Cover |
| Tools & Home Improvement | الأدوات وتحسينات المنزل | Home & Kitchen | Adjustable Reading Lamp; Compact Study Desk Lamp |
| Home Appliances | أجهزة المنزل | Home & Kitchen | Electric Water Kettle; Compact Kitchen Kettle |
| Phones & Accessories | الهواتف الخلوية والإكسسوارات | Electronics | Protective Smartphone Case; Minimal Smartphone Case |
| Nail Care | العناية بالأظافر واليدين والقدمين | Beauty & Personal Care | Press-On Nail Set; Everyday Manicure Nail Set |
| Makeup | مكياج | Beauty & Personal Care | Everyday Lip Color; Soft Matte Lip Color |
| Office & School Supplies | اللوازم المكتبية والمدرسية | Office Supplies | School Study Notebook; Spiral Lecture Notebook |

Verification: MarketplaceCatalogTests creates a disposable database, seeds twice to verify idempotency, loads every public category page, verifies parent counts and exclusions, loads the home page and a product illustration, and checks moderation records.

Local database update: 34 new categories + 6 existing categories; 80 approved products inserted on 23 December 2026. Restart the running application to load the new Razor views and controller behavior.
