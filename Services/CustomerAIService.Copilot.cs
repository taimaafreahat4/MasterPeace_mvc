using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using StockMind.Data;
using StockMind.Models;
using StockMind.Models.Database;

namespace StockMind.Services;

public sealed partial class CustomerAIService
{
    private sealed record CopilotAnswer(string Reply, IReadOnlyList<CustomerChatLink> Links,
        CopilotProposal? Proposal = null, string? NavigateUrl = null, IReadOnlyList<CustomerProductCard>? Cards = null);

    private static string Digits(string text) => string.Concat(text.Select(c => char.GetNumericValue(c) is >= 0 and <= 9
        && char.IsDigit(c) ? (char)('0' + (int)char.GetNumericValue(c)) : c == '٫' ? '.' : c));

    private static decimal? Amount(string text, string pattern)
    {
        var matches = Regex.Matches(Digits(text), pattern, RegexOptions.IgnoreCase);
        var match = matches.Count > 0 ? matches[^1] : Match.Empty;
        return decimal.TryParse(match.Groups[1].Value.Replace(',', '.'), NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out var value) ? value : null;
    }

    private static int? CountIn(string text, string pattern)
    {
        var value = Amount(text, pattern);
        return value is >= 0 and <= 100000 && value == decimal.Truncate(value.Value) ? (int)value.Value : null;
    }

    private static string N(string? value) => CustomerProductSearchService.Normalize(value);
    private static bool NavigationRequested(string text) => HasAny(N(text), "وديني", "ودينى", "خذني", "روح على", "انتقل", "انقلني", "افتح", "فتحلي", "ورجيني صفحه", "go to", "take me to", "open", "navigate");

    private static CustomerListingDraft? LocalListingDraft(string text)
    {
        var clean = Digits(text).Replace("لمتجري:", "").Replace("a product to my store:", "", StringComparison.OrdinalIgnoreCase);
        clean = Regex.Replace(clean, @"^(?:ضيف منتج من الصورة|create a product from this photo)\s*", "", RegexOptions.IgnoreCase);
        var quantity = CountIn(clean, @"(?:كمية|الكمي[هة]|عندي|quantity|stock)\s*[:=]?\s*(\d+)");
        quantity ??= CountIn(clean, @"(?:ضيف|اضف|أضف|اضيف|أضيف|نزّل|نزل|نزلي|ارفع|add|list)\s+(\d+)");
        quantity ??= CountIn(clean, @"(\d+)\s*(?:قطع[هة]|قطعه|وحد[هة]|units|pieces|سماعات|سماع[هة])");
        var price = Amount(clean, @"(?:سعر(?:\s+الجمل[هة]|\s+القطع[هة]|\s+البيع)?|price|بسعر)\s*[:=]?\s*(\d+(?:[.,]\d+)?)");
        price ??= Amount(clean, @"(\d+(?:[.,]\d+)?)\s*(?:دينار|دنانير|JOD)");
        var name = Regex.Replace(clean, @"^\s*(?:بدي\s+)?(?:ضيف|أضف|اضف|اضيف|أضيف|نزللي|نزلي|نزل|ارفع|انشر|add|list|create)\s*(?:منتج\s*(?:جديد\s*)?)?(?:\d+\s*)?", "", RegexOptions.IgnoreCase);
        name = Regex.Split(name, @"[،,;\n]|\s+(?:سعر|بسعر|الكمي[هة]|كمية|عندي|price|quantity|stock|condition|حالته)\b", RegexOptions.IgnoreCase)[0].Trim();
        name = Regex.Replace(name, @"^(?:قطع[هة]|وحد[هة]|units|pieces)\s+(?:من\s+|of\s+)?", "", RegexOptions.IgnoreCase);
        if (name.Length == 0 || !name.Any(char.IsLetter) || HasAny(N(name), "هذا المنتج", "هاي الصوره", "this product")) return null;
        var description = RepliesInArabic(text) ? $"{name}، متوفر للبيع {(HasAny(N(clean), "سعر الجمله") ? "بسعر الجملة" : "حسب الكمية")}." : $"{name}, available for purchase by quantity.";
        return new(name[..Math.Min(200,name.Length)], description, price is > 0 and <= 100000 ? price : null,
            quantity is > 0 ? quantity : null, HasAny(N(clean), "whole lot", "دفعه كامله", "كامل الكميه") ? true : false,
            HasAny(N(clean), "مستعمل", "used") ? "Good" : "New");
    }

    private async Task<CopilotAnswer?> CopilotAsync(string text, long? userId, string role, bool arabic, CancellationToken ct)
    {
        var query = N(text);
        string T(string en, string ar) => arabic ? ar : en;
        CustomerChatLink Link(string en, string ar, string url) => new(T(en, ar), url);
        CopilotAnswer Go(string url, string en, string ar) => new(T("Opening " + en + ".", "رح أفتح لك " + ar + "."), [Link(en, ar, url)], NavigateUrl: url);
        var features = Features(role);
        if (NavigationRequested(text))
        {
            if (role == "seller" && userId is long owner && HasAny(query, "منتج", "product") && !HasAny(query, "اضافه منتج", "add product", "منتجاتي", "راكد"))
            {
                var owned = await db.Products.AsNoTracking().Where(p => p.Seller.UserId == owner && p.Status != "archived").ToListAsync(ct);
                var matches = MatchOwned(owned, query);
                if (matches.Length == 1) return Go($"/Seller/Listings?edit={matches[0].ProductId}#listing-form", matches[0].ProductName, matches[0].ProductName);
            }
            var feature = FallbackFeature(query, features);
            var key = HasAny(query, "سله", "cart", "basket") ? "cart"
                : HasAny(query, "طلباتي", "my orders") ? "orders"
                : HasAny(query, "راكد", "slow stock", "dead stock") ? "surplus"
                : HasAny(query, "اضافه منتج", "add product") ? "listings"
                : HasAny(query, "عروضي", "منتجاتي", "my listings") ? "listings"
                : HasAny(query, "مخزون", "warehouse", "inventory") ? "location"
                : HasAny(query, "مفضله", "favorites") ? "favorites"
                : HasAny(query, "ماركت", "السوق", "marketplace") ? "market"
                : HasAny(query, "مبيعات", "sales") ? "sales"
                : HasAny(query, "ارباح", "finance") ? "finance"
                : HasAny(query, "لوحه", "dashboard") ? (role == "admin" ? "admin" : "seller")
                : HasAny(query, "الرئيسيه", "home") ? "home" : feature?.Key;
            if (key == "home") return Go("/Home/Index", "Home", "الصفحة الرئيسية");
            var target = features.FirstOrDefault(f => f.Key == key);
            if (key == "surplus" && role == "seller") return Go("/Seller/Listings?status=slow", "Slow stock", "المنتجات الراكدة");
            if (target is not null)
            {
                var url = target.Url;
                if (key == "listings" && HasAny(query, "اضافه منتج", "add product")) url += "?add=true#listing-form";
                return Go(url, target.English, target.Arabic);
            }
            if (HasAny(query, "منتج", "product"))
            {
                var name = Regex.Replace(text, @"^.*?(?:منتج|product)\s+", "", RegexOptions.IgnoreCase).Trim();
                var cards = await products.FindNamedOffersAsync(name, null, 3, ct);
                if (cards.Count == 1) return Go(cards[0].ProductUrl, cards[0].Name, cards[0].Name);
                return new(T("Choose the product, or enter its exact name.", "احكيلي اسم المنتج الكامل أو اختاره من نتائج البحث."), [Link("Marketplace", "السوق", "/Market?q=" + Uri.EscapeDataString(name))], Cards: cards);
            }
        }

        if (role == "seller" && userId is long merchant && HasAny(query, "طلب بيع", "طلب من متجري", "طلب الزبون", "incoming order", "sales order") && (AsksAboutOrder(text) || HasAny(query, "تتبع", "تابع", "حاله", "track")))
        {
            var reference = Regex.Match(text, @"\bSM-[a-z0-9-]+\b", RegexOptions.IgnoreCase);
            var items = db.OrderItems.AsNoTracking().Where(i => i.Seller.UserId == merchant);
            if (reference.Success) items = items.Where(i => i.Order.OrderNumber == reference.Value);
            var order = await items.OrderByDescending(i => i.Order.CreatedAt).Select(i => new { i.Order.OrderNumber, i.Order.OrderStatus }).FirstOrDefaultAsync(ct);
            if (order is null) return new(T("No matching sales order was found in your store.", "ما لقيت طلب بيع مطابق بمتجرك."), [Link("Store sales", "مبيعات المتجر", "/Seller/Sales")]);
            return new(T($"Sales order {order.OrderNumber}: {order.OrderStatus}.", $"طلب البيع {order.OrderNumber}: {order.OrderStatus}."), [Link("Order details", "تفاصيل الطلب", "/Seller/SaleDetails?orderNumber=" + Uri.EscapeDataString(order.OrderNumber))]);
        }
        if (role is "buyer" or "guest" && HasAny(query, "موثوق", "توثيق البائع", "توثيق التاجر", "رسوم المنصه", "رسوم الدفع", "تكلفه التوصيل", "كيف بستلم", "كيف استلم", "التوقيع", "الشحن", "الشحنه", "التوصيل", "shipping cost", "delivery charges", "البائع معتمد", "رسوم الشحن", "رسوم التوصيل", "استلام الطلب", "verified seller", "shipping fee", "delivery fee", "confirm receipt") && (!AsksAboutOrder(text) || HasAny(query, "استلام الطلب", "رسوم التوصيل", "رسوم الشحن")))
        {
            var links = new List<CustomerChatLink> { Link("Cart", "السلة", "/Cart/Index"), Link("Site policies", "سياسات الموقع", "/Home/Policies") };
            if (role == "buyer") links.Add(Link("My orders", "طلباتي", "/Orders/Index"));
            return new(T("Marketplace listings come from approved sellers; review the verified badge, item details and seller reviews. Checkout shows the goods total. Sellers confirm any delivery charges before dispatch. StockMind charges the marketplace commission to the seller. After delivery, eligible orders allow receipt confirmation using email verification and a signature on the delivery confirmation page.", "عروض السوق من بائعين معتمدين. راجعي علامة التوثيق وتفاصيل المنتج وتقييمات البائع. الدفع بعرض مجموع المنتجات، والبائع بأكّد أجرة التوصيل قبل الشحن. عمولة المنصة على البائع. بعد التسليم، الطلب المؤهل بيسمح بتأكيد الاستلام باستخدام رمز البريد والتوقيع من صفحة تأكيد الاستلام."), links);
        }

        // Explicit buyer filters are enforced by the catalog query, even when the language model is offline.
        var cityFilter = HasAny(query, "عمان", "amman") ? "Amman" : HasAny(query, "اربد", "irbid") ? "Irbid"
            : HasAny(query, "الزرقاء", "zarqa") ? "Zarqa" : HasAny(query, "العقبه", "aqaba") ? "Aqaba" : null;
        var wholesale = HasAny(query, "بالجمله", "سعر جمله", "سعر الجمله", "wholesale", "bulk", "whole lot");
        var buying = HasAny(query, "بدي", "اشتري", "ابحث", "دور", "find", "buy", "looking for");
        var budget = ExtractMaxPrice(text);
        if (role is "buyer" or "guest" && buying && (cityFilter is not null || wholesale || budget.HasValue))
        {
            var groups = CustomerProductSearchService.KnownProducts(text, arabic);
            if (groups.Count > 0)
            {
                var catalog = CustomerProductSearchService.Purchasable(db);
                if (cityFilter is not null) catalog = catalog.Where(l => (l.FulfillmentLocation != null && l.FulfillmentLocation.City != null && l.FulfillmentLocation.City != ""
                    ? l.FulfillmentLocation.City : l.Product.Seller.City) == cityFilter);
                if (wholesale) catalog = catalog.Where(l => l.SellingMethod == "whole_lot" || l.MinOrderQuantity > 1);
                if (budget.HasValue) catalog = catalog.Where(l => l.SellingMethod == "whole_lot"
                    ? (wholesale ? l.LotPrice / l.LotUnits : l.LotPrice) <= budget : l.UnitPrice <= budget);
                var ids = await catalog.Select(l => l.ListingId).ToArrayAsync(ct);
                var results = await products.FindProductsAsync(groups, null, Math.Clamp(settings.VisualSearch.MaxProductResults, 1, 8), ct, ids);
                var searchTerm = groups[0].Terms.FirstOrDefault(term => term.All(c => char.IsAscii(c))) ?? groups[0].Terms[0];
                var url = "/Market?q=" + Uri.EscapeDataString(searchTerm) + (cityFilter is null ? "" : "&city=" + Uri.EscapeDataString(cityFilter))
                    + (budget.HasValue ? "&maxPrice=" + budget.Value.ToString(CultureInfo.InvariantCulture) : "") + (wholesale ? "&offer=wholesale" : "") + "#marketplace-results";
                return new(results.Products.Count > 0
                    ? T("Here are available products matching your location, budget and selling requirements. Whole-lot cards show the total lot price.", "هاي العروض المتاحة المطابقة للمنطقة والميزانية وطريقة البيع. بطاقة الدفعة بتعرض سعر الدفعة الكامل.")
                    : T("No available products match all these filters. Which filter would you like to relax?", "ما لقيت عروض تطابق كل الشروط. أي شرط بدك نوسّع؟"), [Link("Filtered marketplace", "نتائج السوق", url)], Cards: results.Products);
            }
        }
        if (role != "seller" || userId is not long id) return null;
        var priceCommand = HasAny(query, "نزل سعر", "نزلي سعر", "نزل اسعار", "خفض سعر", "خفض اسعار", "خصم", "reduce price", "discount", "lower price")
            && (HasAny(query, "نسبه", "بالمئه", "percent") || Regex.IsMatch(Digits(text), @"\d+\s*[%٪]"));
        var recount = HasAny(query, "عديت", "جرد", "عددت", "المخزون صار", "stock count", "counted", "set stock");
        var slow = HasAny(query, "راكد", "تكلفه التخزين", "تكلفه تخزين", "راس المال المحبوس", "راكدات", "بطيئ", "بطيء", "dead stock", "slow moving", "slow stock");
        var publish = HasAny(query, "اعرض الراكد", "انشر الراكد", "بيع الراكد", "اعرض الفائض", "نشر الفائض", "list surplus", "publish surplus", "liquidate");
        var purchase = HasAny(query, "شو رايك اشتري", "تنصحني اشتري", "هل اشتري", "بدي اشتري بضاعه", "should i buy", "should i stock", "buy stock");
        var pricing = HasAny(query, "سعرلي", "سعر مقترح", "بكم ابيع", "كم ابيع", "بقديش ابيع", "كيف اسعر", "سعر مناسب", "سعر السوق", "تسعير", "pricing", "suggest a price", "market price");
        if (!(priceCommand || recount || slow || publish || purchase || pricing)) return null;
        var seller = await db.SellerProfiles.AsNoTracking().SingleOrDefaultAsync(s => s.UserId == id && s.VerificationStatus == "approved", ct);
        if (seller is null) return new(T("Complete store approval first.", "لازم متجرك يكون معتمد أولاً."), [Link("Store profile", "ملف المتجر", "/Seller/StoreProfile")]);
        var ownedProducts = await db.Products.AsNoTracking().Include(p => p.Inventory).Include(p => p.Category).Include(p => p.Listings)
            .Where(p => p.SellerId == seller.SellerId && p.Status != "archived" && (p.Sku == null || !p.Sku.StartsWith(SellerBundleStock.SkuPrefix))).ToListAsync(ct);
        var revising = HasAny(query, "عدل المعاينه", "revise preview");
        var matched = MatchOwned(ownedProducts, query);
        var update = revising ? text.Split('\n').Last() : text;
        var categories = await db.Categories.AsNoTracking().Where(c => c.IsActive).ToListAsync(ct);
        var category = categories.OrderByDescending(c => c.CategoryName.Length).FirstOrDefault(c => N(c.CategoryName).Length > 0 && (query.Contains(N(c.CategoryName)) || MarketplaceCatalog.Find(c.CategoryName) is { } entry && query.Contains(N(entry.Arabic))));
        if (priceCommand)
        {
            var percentage = Amount(update, @"(\d+(?:[.,]\d+)?)\s*(?:[%٪]|بالم[ئء]ه|percent)") ?? Amount(update, @"(?:بنسب[هة]|نسب[هة]|by)\s*(\d+(?:[.,]\d+)?)");
            if (revising && !percentage.HasValue) percentage = Amount(update, @"(\d+(?:[.,]\d+)?)\s*$");
            if (percentage is not (> 0 and < 100)) return new(T("What discount percentage should I apply?", "كم نسبة الخصم المطلوبة؟"), []);
            if (category is not null && (matched.Length == 0 || HasAny(query, "الفئه", "فئه", "category", "كل ")))
            {
                var ids = CategoryTree.Descendants(categories, category.CategoryId);
                matched = ownedProducts.Where(p => ids.Contains(p.CategoryId)).ToArray();
            }
            if (matched.Length == 0 && !HasAny(query, "كل المنتجات", "all products")) return new(T("Which product or category should I discount?", "أي منتج أو فئة بدك أخفّض سعرها؟"), []);
            if (matched.Length == 0 && category is null) matched = ownedProducts.ToArray();
            var changes = matched.SelectMany(p => p.Listings.Where(l => l.Status == "active" && Commerce.Price(l) > 0)
                .Select(l => new CopilotChange(p.ProductId, l.ListingId, p.ProductName, Commerce.Price(l),
                    Math.Max(.01m, decimal.Round(Commerce.Price(l) * (100 - percentage.Value) / 100, 2)), WholeLot: l.SellingMethod == "whole_lot"))).ToArray();
            if (changes.Length == 0) return new(T("No active priced listings match.", "ما في عروض نشطة مطابقة."), []);
            if (changes.Length > 100) return new(T("Select a smaller category (up to 100 listings per confirmation).", "اختاري فئة أصغر، حتى 100 عرض بكل تأكيد."), []);
            return new(T($"Review the {percentage}% discount on {changes.Length} listings. Prices shown for whole lots are the total lot prices.", $"راجعي خصم {percentage}% على {changes.Length} عرض. سعر الدفعة هو سعرها الكامل."), [], new("price", T("Price changes", "تعديل الأسعار"), changes));
        }
        if (recount)
        {
            var count = CountIn(update, @"(?:عديت|عدّيت|عددت|counted|set stock to|صار|جرد)\s*(\d+)");
            count ??= CountIn(update, @"(\d+)\s*(?:قطع[هة]|كرتون[هة]|وحد[هة]|units|cartons|pieces)");
            if (revising && !count.HasValue) count = CountIn(update, @"(\d+)");
            if (matched.Length != 1) return new(T("Which exact product did you count?", "شو اسم المنتج اللي جردتيه بالضبط؟"), [Link("Inventory", "المخزون", "/SellerLocations")]);
            if (HasAny(N(update), "كرتون", "carton", "box") || !revising && HasAny(query, "كرتون", "carton", "box"))
            {
                var per = CountIn(text, @"(?:كل\s+كرتون[هة]|بالكرتون[هة]|per carton|each carton)\s*(?:فيها\s*|contains\s*)?(\d+)");
                per ??= CountIn(text, @"(\d+)\s*(?:قطع[هة]|units|pieces)\s*(?:بالكرتون[هة]|في كل كرتون[هة]|per carton)");
                per ??= CountIn(text, @"\n\s*(\d+)\s*(?:قطع[هة]|units|pieces)?\s*$");
                if (per is null or 0) return new(T("How many units are in each carton?", "كم قطعة داخل كل كرتونة؟"), []);
                if (count.HasValue && (long)count.Value * per.Value <= 100000) count *= per; else count = null;
            }
            if (count is null) return new(T("How many physical units did you count?", "كم قطعة عدّيتي؟"), []);
            var product = matched[0];
            var rows = await db.ProductLocationInventories.AsNoTracking().Include(r => r.Location).Where(r => r.ProductId == product.ProductId && r.Location.IsActive).ToListAsync(ct);
            var matchingLocations = rows.Where(r => !string.IsNullOrWhiteSpace(r.Location.Name) && query.Contains(N(r.Location.Name))).ToArray();
            var location = rows.Count == 1 ? rows[0] : matchingLocations.Length == 1 ? matchingLocations[0] : null;
            if (rows.Count > 1 && location is null) return new(T("Which branch did you count?", "في أي فرع عملتي الجرد؟") + "\n" + string.Join("، ", rows.Select(r => r.Location.Name)), []);
            var reserved = location?.ReservedQuantity ?? product.Inventory?.ReservedQuantity ?? 0;
            if (count < reserved) return new(T($"There are {reserved} reserved units. Review reservations before reducing stock.", $"في {reserved} قطعة محجوزة. راجعي الحجوزات قبل تخفيض المخزون."), [Link("Inventory", "المخزون", "/SellerLocations")]);
            return new(T("Review the physical count. Existing reservations are preserved.", "راجعي عدد القطع الفعلي. الكمية المحجوزة تبقى محسوبة."), [], new("stock", T("Stock count", "جرد المخزون"), [new(product.ProductId, null, product.ProductName + (location is null ? "" : " — " + location.Location.Name), location?.AvailableQuantity ?? product.Inventory?.AvailableQuantity ?? 0, count.Value, LocationId: location?.LocationId)]));
        }

        var stock = await ReadStockAsync(db, seller.SellerId, ownedProducts, ct);
        var slowStock = stock.Where(p => p.Slow)
            .OrderByDescending(p => p.Free * (p.Product.Inventory!.UnitCost ?? 0)).ToArray();
        if (publish)
        {
            var candidates = matched.Length == 1 ? stock.Where(s => s.Product.ProductId == matched[0].ProductId).ToArray() : slowStock;
            if (candidates.Length != 1) return new(T("Which surplus product should I prepare?", "أي منتج فائض بدك أجهّز عرضه؟") + "\n" + string.Join("\n", candidates.Take(8).Select(s => $"• {s.Product.ProductName} — {s.Free}")), [Link("Stock actions", "المخزون الراكد", "/Surplus/Center")]);
            var item = candidates[0];
            var listing = item.Product.Listings.Where(l => l.Status == "active").OrderByDescending(l => l.ListingId).FirstOrDefault();
            if (listing is null || Commerce.UnitPrice(listing) <= 0) return new(T("Set a selling price for this product first.", "حددي سعر البيع لهذا المنتج أولاً."), [Link("Edit listing", "تعديل العرض", $"/Seller/Listings?edit={item.Product.ProductId}")]);
            var units = CountIn(text, @"(\d+)\s*(?:قطعه|قطعة|units|pieces)") ?? item.Free;
            if (units <= 0 || units > item.Free) return new(T("Choose a quantity within available stock.", "اختاري كمية ضمن المخزون المتاح."), []);
            var method = revising && HasAny(N(update), "بالقطعه", "بالكميه", "per unit", "by quantity", "whole lot", "دفعه كامله") ? N(update) : query;
            var whole = HasAny(method, "whole lot", "دفعه كامله", "كامل الكميه")
                || !HasAny(method, "بالقطعه", "بالكميه", "per unit", "by quantity") && item.Sold == 0;
            var unit = Math.Max(.01m, decimal.Round(Commerce.UnitPrice(listing) * .85m, 2));
            if (item.Product.Inventory!.UnitCost is decimal cost) unit = Math.Max(unit, decimal.Ceiling(cost * 100m / .7m) / 100m);
            var overridePrice = Amount(update, @"(?:سعر القطع[هة]|سعر التصفي[هة]|بسعر|unit price)\s*[:=]?\s*(\d+(?:[.,]\d+)?)");
            if (overridePrice.HasValue)
            {
                if (overridePrice is <= 0 or > 100000 || item.Product.Inventory!.UnitCost is decimal known && overridePrice * .7m < known)
                    return new(T("Choose a unit price covering cost and commission.", "اختاري سعر قطعة بغطّي التكلفة والعمولة."), []);
                unit = decimal.Round(overridePrice.Value, 2);
            }
            var nowPrice = whole ? unit * units : unit;
            if (nowPrice > 9999999999.99m) return new(T("Reduce the lot size.", "قلّلي حجم الدفعة."), []);
            var clearanceNote = overridePrice.HasValue
                ? T("Using your unit price. Confirmation pauses the existing listing and submits the offer for approval.", "استخدمت سعر القطعة اللي حددتيه. التأكيد بوقف العرض الحالي وبيرسل التعديل للإدارة.")
                : T("Suggested stock clearance price: 15% below the current unit price, adjusted for known cost and commission. Confirmation pauses the existing listing and submits it for approval.", "اقترحت خصم 15% مع مراعاة التكلفة المعروفة والعمولة. التأكيد بوقف العرض الحالي وبيرسل التعديل لموافقة الإدارة.");
            return new(clearanceNote, [], new("surplus", T("Surplus listing", "عرض الفائض"), [new(item.Product.ProductId, listing.ListingId, item.Product.ProductName, whole ? Commerce.UnitPrice(listing) * units : Commerce.UnitPrice(listing), nowPrice, units, listing.FulfillmentLocationId, whole)]));
        }
        if (slow)
        {
            if (slowStock.Length == 0) return new(T("No stock meets the slow-moving criteria (at least 30 days old without sales in the past 90 days, or over 180 days of coverage).", "ما في منتجات تحقق معيار الركود: عمر المنتج 30 يوم أو أكثر بدون مبيعات بآخر 90 يوم، أو تغطية فوق 180 يوم."), [Link("Stock actions", "إدارة المخزون", "/Surplus/Center")]);
            var total = slowStock.Sum(p => p.Free * (p.Product.Inventory!.UnitCost ?? 0));
            var missing = slowStock.Count(p => p.Product.Inventory!.UnitCost is null);
            var storageRate = Amount(text, @"(?:تكلف[هة] تخزين القطع[هة] شهريا|تكلف[هة] التخزين|التخزين للقطع[هة]|storage per unit per month)\s*(\d+(?:[.,]\d+)?)");
            var storageEstimate = storageRate.HasValue ? T($"Estimated monthly storage for free units: JOD {slowStock.Sum(p => p.Free * storageRate.Value):N2}.", $"تكلفة التخزين الشهرية المقدرة للقطع المتاحة: {slowStock.Sum(p => p.Free * storageRate.Value):N2} د.أ.") : T("Include “storage per unit per month 0.10” with your actual rate to calculate storage.", "لحساب التخزين اكتبي مع السؤال «تكلفة التخزين 0.10» واستبدليها بالتكلفة الشهرية الفعلية لكل قطعة.");
            var lines = slowStock.Take(8).Select(p => $"• {p.Product.ProductName} | {p.Free} {T("units", "قطعة")} | {T("coverage", "التغطية")} {(p.Sold == 0 ? T("no recorded sales", "بدون مبيعات مسجلة") : $"{p.Free * 90m / p.Sold:N0} {T("days", "يوم")}")} | {T("capital", "رأس المال")} {(p.Product.Inventory!.UnitCost is decimal cost ? $"JOD {p.Free * cost:N2}" : T("unknown", "غير مسجل"))} — {(p.Sold == 0 ? T("list the surplus as a whole lot", "اعرضي الفائض دفعة واحدة بالسوق") : p.Free * 90m / p.Sold > 365 ? T("bundle with a faster item", "اعملي حزمة مع منتج أسرع") : T("try a limited discount", "جرّبي خصم لفترة محدودة"))}");
            return new(T($"{slowStock.Length} slow products. Known tied-up capital JOD {total:N2}; {missing} lack cost records.", $"عندك {slowStock.Length} منتج راكد. رأس المال المحبوس المعروف {total:N2} د.أ، و{missing} منتجات بدون تكلفة مسجلة.") + "\n" + storageEstimate + "\n" + string.Join("\n", lines), slowStock.Take(3).Select(p => Link(p.Product.ProductName, p.Product.ProductName, $"/Surplus/Center?productId={p.Product.ProductId}")).Append(Link("All stock actions", "كل توصيات المخزون", "/Surplus/Center")).ToArray());
        }
        if (pricing)
        {
            if (matched.Length != 1) return new(T("Which product do you want to price?", "أي منتج بدك أقترح سعره؟"), []);
            var p = matched[0];
            var offers = await CustomerProductSearchService.Purchasable(db).Where(l => l.Product.SellerId != seller.SellerId && l.Product.CategoryId == p.CategoryId).ToListAsync(ct);
            var comparable = offers.Where(l => N(l.Product.ProductName) == N(p.ProductName)).Select(Commerce.UnitPrice).Where(x => x > 0).Order().ToArray();
            var current = p.Listings.Where(l => l.Status == "active").OrderByDescending(l => l.ListingId).FirstOrDefault();
            decimal? market = comparable.Length == 0 ? null : comparable[comparable.Length / 2];
            decimal? floor = p.Inventory?.UnitCost is decimal cost ? decimal.Ceiling(cost * 100m / .7m) / 100m : null;
            var local = Amount(text, @"(?:سعر السوق|السوق المحلي|local price)\s*[:=]?\s*(\d+(?:[.,]\d+)?)");
            var suggested = local is > 0 && market is > 0 ? Math.Min(local.Value, market.Value) : local ?? market ?? (current is null ? floor : Commerce.UnitPrice(current));
            if (suggested.HasValue && floor.HasValue) suggested = Math.Max(suggested.Value, floor.Value);
            return new(T($"{p.ProductName}: local quote {(local is > 0 ? $"JOD {local:N2}" : "not supplied")}, marketplace comparison { (market.HasValue ? $"JOD {market:N2} ({comparable.Length} matching offers)" : "unavailable")}. Cost plus commission floor: { (floor.HasValue ? $"JOD {floor:N2}" : "unknown")}. Suggested unit price: { (suggested.HasValue ? $"JOD {suggested:N2}" : "need cost/price")}. { (slowStock.Any(s => s.Product.ProductId == p.ProductId) ? "Consider a discount now if it covers cost." : "Review demand before discounting.")}", $"{p.ProductName}: سعر السوق المحلي المدخل {(local is > 0 ? $"{local:N2} د.أ" : "غير مسجل")}، مقارنة الماركت بليس {(market.HasValue ? $"{market:N2} د.أ ({comparable.Length} عروض مطابقة)" : "غير متوفرة")}. حد تغطية التكلفة والعمولة {(floor.HasValue ? $"{floor:N2} د.أ" : "غير معروف")}. السعر المقترح للقطعة {(suggested.HasValue ? $"{suggested:N2} د.أ" : "نحتاج التكلفة أو السعر")}. {(slowStock.Any(s => s.Product.ProductId == p.ProductId) ? "راجعي الخصم الآن إذا غطّى التكلفة." : "راجعي الطلب قبل الخصم.")}"), [Link("Edit listing", "تعديل العرض", $"/Seller/Listings?edit={p.ProductId}")]);
        }
        if (purchase)
        {
            var quantity = CountIn(text, @"(\d+)\s*(?:قطعه|قطعة|وحده|units|pieces)") ?? CountIn(text, @"(?:اشتري|أشتري|buy)\s*(\d+)");
            var cost = Amount(text, @"(?:التكلفة|التكلفه|تكلف[هة]|تكلف[هة] القطع[هة]|سعر الشراء|unit cost|cost)\s*(\d+(?:[.,]\d+)?)");
            var selling = Amount(text, @"(?:سعر البيع|سعر بيع|أبيع|ابيع|selling price|sell for)\s*(\d+(?:[.,]\d+)?)");
            if (quantity is null or 0 || cost is null or 0 || selling is null or 0)
                return new(quantity is null or 0 ? T("Wait — how many units are you considering?", "Wait — كم قطعة بدك تشتري؟")
                    : cost is null or 0 ? T("Wait — what is the supplier unit cost?", "Wait — كم تكلفة القطعة من المورّد؟")
                    : T("Wait — what is the selling price per unit?", "Wait — كم سعر البيع المتوقع للقطعة؟"), [Link("Purchase analysis", "تحليل الشراء", "/Purchase")]);
            category ??= matched.Length == 1 ? matched[0].Category : SellerCatalog.MatchStoreCategory(categories, seller.BusinessCategory);
            if (category is null) return new(T("Which category is the new product in?", "شو فئة المنتج الجديد؟"), []);
            var city = cityFilter ?? seller.City;
            var quote = new PurchaseForm { CategoryId = category.CategoryId, ProductName = matched.Length == 1 ? matched[0].ProductName : category.CategoryName,
                Quantity = quantity.Value, UnitCost = cost.Value, SellingPrice = selling.Value,
                VisitorsPerDay = seller.AverageVisitorsPerDay,
                ConfirmedCustomerUnits = CountIn(text, @"(?:طلبات مؤكده|طلبات مؤكدة|confirmed)\s*(\d+)"),
                SupplierLeadTimeDays = CountIn(text, @"(?:التوريد|lead time)\s*(\d+)") ?? 14,
                Planning = new() { Channel = HasAny(query, "اونلاين", "online", "ماركت") ? PurchaseChannel.StockMind : PurchaseChannel.InStore,
                    InboundTotal = Amount(text, @"(?:الشحن|shipping)\s*(\d+(?:[.,]\d+)?)") ?? 0, CustomerCity = city } };
            var dateMatch = Regex.Match(Digits(text), @"\b\d{4}-\d{2}-\d{2}\b");
            if (DateOnly.TryParseExact(dateMatch.Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var needed)) quote.NeededBy = needed;
            if (HasAny(query, "رمضان", "ramadan") && quote.NeededBy is null) return new(T("Wait — Ramadan timing matters. What is the required arrival date (YYYY-MM-DD)?", "Wait — توقيت رمضان مهم. شو آخر تاريخ لازم توصل فيه البضاعة؟ اكتبيه بصيغة YYYY-MM-DD."), [Link("Purchase analysis", "تحليل الشراء", "/Purchase")]);
            if (quote.NeededBy < DateOnly.FromDateTime(DateTime.UtcNow)) return new(T("The deadline has passed. What is the new deadline (YYYY-MM-DD)?", "الموعد مرّ، شو التاريخ الجديد المطلوب بصيغة YYYY-MM-DD؟"), []);
            var evidence = await new PurchaseEvidenceService(db).LoadAsync(seller.SellerId, quote, null, city, seller.Country, ct);
            var result = PurchaseDecisionEngine.Evaluate(quote, DateOnly.FromDateTime(DateTime.UtcNow), city ?? "", null, null, null, evidence);
            var snapshot = result.Details!.Snapshot!;
            var verdict = snapshot.Verdict switch
            {
                PurchaseVerdict.Buy => T("Buy", "Buy · اشتري"),
                PurchaseVerdict.TrialOrder => T("Buy less", "Buy less · اشتري كمية أقل"),
                PurchaseVerdict.DoNotBuy => T("Wait — do not buy this quote", "Wait · تجنّبي الشراء بهذا العرض"),
                _ => T("Wait", "Wait · استني")
            };
            var timing = quote.NeededBy is { } deadline
                ? T($"Expected arrival {snapshot.CustomerArrival:yyyy-MM-dd}, required by {deadline:yyyy-MM-dd}.", $"الوصول المتوقع {snapshot.CustomerArrival:yyyy-MM-dd}، والموعد المطلوب {deadline:yyyy-MM-dd}.")
                : T("No seasonal deadline specified.", "ما حددتي موعد موسمي.");
            var confidence = result.Details.Confidence switch
            {
                PurchaseConfidence.High => T("High", "عالية"),
                PurchaseConfidence.Medium => T("Medium", "متوسطة"),
                _ => T("Low", "منخفضة")
            };
            return new($"{verdict} — {PurchasePresentation.Reason(result, arabic)}\n{T("Suggested quantity", "الكمية المقترحة")}: {snapshot.RecommendedUnits}\n{T("Confidence in estimate", "الثقة بالتقدير")}: {confidence}\n{timing}\n{T("Location", "الموقع")}: {city ?? T("unknown", "غير معروف")} · {T("Customers", "الزبائن")}: {seller.TargetCustomers ?? T("unknown", "غير محدد")}\n{T("Estimate assumes unstated shipping costs are zero, 5% returns and 14-day lead time unless specified. Review the full purchase form before buying.", "التقدير يفترض تكاليف الشحن غير المدخلة صفر، مرتجعات 5%، والتوريد 14 يوم إلا إذا حددتي غير هيك. راجعي نموذج الشراء الكامل.")}", [Link("Purchase analysis", "تحليل الشراء", "/Purchase")]);
        }
        return null;
    }

    internal sealed record StockRow(Product Product, int Free, long Sold)
    {
        public bool Slow => Sold == 0 ? Product.CreatedAt <= DateTime.UtcNow.AddDays(-30) : Free * 90m / Sold > 180;
    }

    internal static async Task<StockRow[]> ReadStockAsync(StockMindDb db, long sellerId, IEnumerable<Product> ownedProducts, CancellationToken ct)
    {
        var since = DateTime.UtcNow.AddDays(-90);
        var sales = await db.OrderItems.AsNoTracking().Where(i => i.SellerId == sellerId && i.Order.OrderStatus == "delivered"
            && i.Order.GuestEmail != RecommendationDemo.SimulatedSalesEmail
            && !i.Order.Shipments.Any(s => s.ShipmentEvents.Any(e => e.EventDescription == TestDelivery.Completed))
            && (i.Order.Shipments.Where(s => s.SellerId == sellerId).Max(s => s.DeliveredAt) ?? i.Order.CreatedAt) >= since)
            .Select(i => new { i.Listing.ProductId, Units = i.Quantity * (long)(i.UnitsPerLot ?? 1) }).ToListAsync(ct);
        var sold = sales.GroupBy(s => s.ProductId).ToDictionary(g => g.Key, g => g.Sum(s => s.Units));
        return ownedProducts.Where(p => p.Inventory != null && p.Inventory.AvailableQuantity > p.Inventory.ReservedQuantity)
            .Select(p => new StockRow(p, p.Inventory!.AvailableQuantity - p.Inventory.ReservedQuantity,
                sold.GetValueOrDefault(p.ProductId))).ToArray();
    }

    private static Product[] MatchOwned(IReadOnlyList<Product> owned, string query)
    {
        var exact = owned.Where(p => N(p.ProductName).Length > 0 && query.Contains(N(p.ProductName)) || !string.IsNullOrWhiteSpace(p.Sku) && query.Contains(N(p.Sku))).ToArray();
        if (exact.Length > 0) return exact;
        var terms = CustomerProductSearchService.KnownProducts(query, false).SelectMany(g => g.Terms).ToArray();
        return owned.Where(p => terms.Any(term => N(p.ProductName).Contains(N(term)))).ToArray();
    }
}
