using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using StockMind.Data;
using StockMind.Models;

namespace StockMind.Services;

public sealed class CustomerProductSearchService(StockMindDb db, CustomerChatClient chat, IWebHostEnvironment environment,
    ILogger<CustomerProductSearchService> logger)
{
    private const int MaxPhotoBytes = 5 * 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly JsonElement ComparisonSchema = JsonSerializer.Deserialize<JsonElement>("""
        {
          "type": "object",
          "properties": {
            "matches": {
              "type": "array", "items": {
                "type": "object", "properties": { "listingId": { "type": "integer" } },
                "required": ["listingId"], "additionalProperties": false
              }
            }
          },
          "required": ["matches"], "additionalProperties": false
        }
        """);
    private static readonly HashSet<string> StopWords = new(
        "a an the to in and or on for with is it this that these of from me please can find show search want link product products catalog store stock website image photo red black blue white brown green color في من على عن هاد هاي هذا هذه بدي اريد ممكن موجود موجوده الموقع المتجر صور صوره الصوره رابط نفس اعطيني اذا انه يلي يلي بدور لون اسود ابيض احمر ازرق تحت اقل مثل شبه بالمتجر بالموقع السله سله شراء"
            .Split(' '), StringComparer.Ordinal);

    public async Task<IReadOnlyList<CustomerCatalogCategory>> CategoriesAsync(CancellationToken cancellationToken)
    {
        var rows = await db.Categories.AsNoTracking().Where(x => x.IsActive)
            .OrderBy(x => x.CategoryName).Select(x => new { x.CategoryId, x.CategoryName }).ToListAsync(cancellationToken);
        return rows.Select(x => new CustomerCatalogCategory(x.CategoryId, x.CategoryName, $"/Market?category={x.CategoryId}")).ToList();
    }

    internal static IQueryable<StockMind.Models.Database.Listing> Purchasable(StockMindDb database) =>
        Commerce.Available(database).Where(x => x.Product.Inventory != null
            && (x.SellingMethod == "whole_lot"
                ? x.LotPrice > 0 && x.LotUnits > 0 && x.ListingQuantity >= x.LotUnits
                    && x.Product.Inventory.AvailableQuantity - x.Product.Inventory.ReservedQuantity >= x.LotUnits
                : x.UnitPrice > 0 && x.ListingQuantity >= x.MinOrderQuantity
                    && x.Product.Inventory.AvailableQuantity - x.Product.Inventory.ReservedQuantity >= x.MinOrderQuantity));

    private static readonly (string Arabic, string English, string Aliases)[] ProductVocabulary =
    [
        ("نظارات", "sunglasses", "نظارة|نظاره|نظارت|نظارات|نضاره|نضارة|نضارات|نظاره شمسيه|sunglasses|sunglass|sun glasses|eyewear|glasses"),
        ("فساتين", "dresses", "فستان|فستين|فساتين|فستانين|درِس|دريس|dress|dresses|driss|gown|gowns"),
        ("ساعات", "watches", "ساعة|ساعه|ساعات|ساعه يد|ساعه ذكيه|watches|watch|wristwatch|smartwatch|smart watch"),
        ("جاكيتات ومعاطف", "jackets and coats", "جاكيت|جاكيتات|جكيت|جاكيت جلد|ستره|سترات|معطف|معاطف|jacket|jackets|coat|coats|blazer|blazers|bomber|outerwear"),
        ("شورتات", "shorts", "شورت|شورتات|shorts|bermuda"),
        ("بلوزات وكنزات", "tops and sweaters", "بلوزه|بلوزات|كنزه|كنزات|بلايز|سويتر|sweater|pullover|blouse|jumper"),
        ("تيشيرتات", "T-shirts", "تيشرت|تيشيرت|تي شيرت|t shirt|tshirt|tee"),
        ("سماعات خارجية", "speakers", "مكبر صوت|مكبرات صوت|سبيكر|speaker|speakers"),
        ("سماعات أذن", "headphones", "سماعه|سماعات|سماعه بلوتوث|سماعات بلوتوث|سماعه اذن|سماعات اذن|سماعه راس|سماعات راس|headphone|headphones|earbuds|headset"),
        ("أحذية", "shoes", "حذاء|احذيه|جزمه|جزم|كندره|كندرات|shoes|shoe|sneaker|sneakers"),
        ("شنط", "bags", "شنطه|شنط|حقيبه|حقايب|حقائب|bag|bags|handbag|backpack|tote"),
        ("ماوس", "computer mice", "ماوس|فاره|ماوسات|mouse|mice"),
        ("كيبورد", "keyboards", "كيبورد|لوحه مفاتيح|keyboard|keyboards"),
        ("إضاءة", "lamps", "لمبه|مصباح|اباجوره|اضاءه|lamp|lamps"),
        ("أكواب وفناجين", "mugs", "كوب|اكواب|مج|فنجان|فناجين|كاسه|كاس|اشرب فيه القهوه|اشرب فيه الشاي|فنجان قهوه|mug|mugs|coffee cup|tea cup|cup|cups"),
        ("زيت زيتون", "olive oil", "زيت زيتون|olive oil"),
        ("كابلات", "cables", "كيبل|كابل|سلك|كابلات|cable|cables"),
        ("علب تخزين", "storage boxes", "علبه تخزين|علب تخزين|صندوق تخزين|storage box|storage boxes|organizer"),
        ("أجهزة طبخ", "cookers", "طنجره|طناجر|قدر|قدور|مقلاه|مقالي|قلايه|طبخ|cooker|cookers|cookware|frying pan|saucepan|pot"),
        ("أدوات المائدة", "tableware", "صحون|صحن|اطباق|طبق|ملاعق|معلقه|شوك|سكاكين|سكين|tableware|dinnerware|plate|plates|cutlery|spoon|fork|knife"),
        ("جوارب", "socks", "جوارب|جرابات|جراب|كلسات|sock|socks"),
        ("قفازات", "gloves", "قفاز|قفازات|كفوف|gloves|glove"),
        ("بيجامات", "pajamas", "بيجامه|بجامه|بيجامات|بجامات|pajama|pajamas|pyjama|pyjamas"),
        ("أجهزة وأدوات المطبخ", "kitchen appliances", "خلاط|غلايه|عجانه|محضره طعام|blender|kettle|mixer|food processor")
    ];

    internal static readonly string[] ColorWords =
    [
        "black|اسود|سوداء|سودا",
        "white|ابيض|بيضاء|بيضا",
        "red|احمر|حمراء|حمرا",
        "blue|ازرق|زرقاء|زرقا",
        "green|اخضر|خضراء|خضرا",
        "brown|بني|بنيه",
        "gold|ذهبي|ذهبيه",
        "silver|فضي|فضيه"
    ];

    internal static IReadOnlyList<ShoppingGroup> KnownProducts(string query, bool arabic)
    {
        var normalized = Regex.Replace(Normalize(query), @"\b(?:بعد|خلال|لمده) ساعه\b", "");
        var words = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var withoutArticles = string.Join(' ', words.Select(word =>
        {
            if (word.Length > 3 && word[0] is 'و' or 'ب' && word[1] >= '\u0600') word = word[1..];
            return word.StartsWith("ال", StringComparison.Ordinal) && word.Length > 4 ? word[2..] : word;
        }));
        var isDrinkware = new[] { "قهوه", "شاي", "coffee", "tea" }.Any(term => PhraseIn(withoutArticles, term)
                || PhraseIn(normalized, term) || PhraseIn(normalized, "ل" + term) || PhraseIn(normalized, "لل" + term))
            && new[] { "اناء", "وعاء", "اشرب", "drink", "drinking" }.Any(term => PhraseIn(withoutArticles, term) || PhraseIn(normalized, term));
        var groups = ProductVocabulary.Select(item => (item, terms: item.Aliases.Split('|').Select(Normalize).ToArray()))
            .Where(item => item.terms.Any(term => PhraseIn(normalized, term) || PhraseIn(withoutArticles, term))
                || (isDrinkware && item.item.English == "mugs"))
            .Select(item => new ShoppingGroup(arabic ? item.item.Arabic : item.item.English, item.terms, [])).ToArray();
        if (groups.Length == 1)
            groups[0] = groups[0] with { Attributes = ColorWords.Where(colors =>
                colors.Split('|').Any(color => PhraseIn(normalized, color) || PhraseIn(withoutArticles, color))).ToArray() };
        return groups;
    }

    internal sealed record ShoppingGroup(string Label, IReadOnlyList<string> Terms, IReadOnlyList<string> Attributes);
    internal sealed record ShoppingResults(IReadOnlyList<CustomerProductCard> Products, IReadOnlyList<string> Missing);

    internal sealed record CatalogOption(CustomerProductCard Card, string Description, int? LotUnits, int Score, int Relevance);

    internal async Task<IReadOnlyList<CatalogOption>> CatalogContextAsync(string query, long[] priorProductIds,
        long? pageListingId, decimal? maxPrice, long? excludedSellerUserId, CancellationToken cancellationToken)
    {
        var listings = Purchasable(db);
        if (excludedSellerUserId is long sellerUserId)
            listings = listings.Where(x => x.Product.Seller.UserId != sellerUserId);
        if (maxPrice is decimal budget)
            listings = listings.Where(x => x.SellingMethod == "whole_lot" ? x.LotPrice <= budget : x.UnitPrice <= budget);
        var catalog = await CatalogRows(listings).ToListAsync(cancellationToken);
        var queryTerms = Terms([query]).ToHashSet();
        var aliases = KnownProducts(query, false).SelectMany(group => group.Terms).ToArray();
        var categoryTerms = CategoryAliases(query);
        return catalog.Select(row =>
        {
            var title = Normalize(row.Name);
            var details = Normalize(row.Description);
            var category = Normalize(row.Category);
            var relevance = queryTerms.Count(Terms([title]).ToHashSet().Contains) * 5
                + queryTerms.Count(Terms([details]).ToHashSet().Contains)
                + (aliases.Any(term => PhraseIn(title, term)) ? 12 : 0)
                + (categoryTerms.Any(term => PhraseIn(category, term)) ? 10 : 0);
            var score = relevance + (priorProductIds.Contains(row.ProductId) ? 7 : 0)
                + (row.ListingId == pageListingId ? 15 : 0);
            var description = row.Description ?? "";
            return new CatalogOption(ToCard(row, null), description[..Math.Min(description.Length, 320)], row.LotUnits, score, relevance);
        }).OrderByDescending(row => row.Score).ThenBy(row => row.Card.Price).ThenBy(row => row.Card.ListingId)
            .Take(100).ToArray();
    }

    internal static string[] CategoryAliases(string query)
    {
        var normalized = Normalize(query);
        var groups = new (string[] Terms, string[] Categories)[]
        {
            (["ادوات", "مطبخ", "منزل", "بيت", "kitchen", "home", "household", "cookware", "utensils"], ["home", "kitchen", "household", "منزل", "مطبخ"]),
            (["البس", "لبسه", "طلعه", "عزومه", "تخرج", "graduation", "dinner", "outing", "ملابس", "لبس", "عرس", "زفاف", "مناسبه", "wedding", "clothing", "fashion", "outfit"], ["clothing", "fashion", "apparel", "accessories", "ملابس", "اكسسوارات"]),
            (["الكترونيات", "الكترونيه", "كمبيوتر", "تكنولوجيا", "electronics", "computer", "tech"], ["electronics", "computer", "الكترونيات"]),
            (["رياضه", "رياضي", "جيم", "sport", "fitness", "gym"], ["sports", "fitness", "رياضه"]),
            (["جمال", "مكياج", "عنايه", "beauty", "cosmetics"], ["beauty", "personal care", "جمال", "عنايه"]),
            (["اكل", "مواد غذائيه", "food", "grocery"], ["food", "grocery", "غذائيه"])
        };
        return groups.Where(group => group.Terms.Any(term => normalized.Contains(term, StringComparison.Ordinal)))
            .SelectMany(group => group.Categories).Distinct().ToArray();
    }

    internal async Task<IReadOnlyList<CustomerProductCard>> FindNamedOffersAsync(string query, decimal? budget, int limit,
        CancellationToken cancellationToken, long[]? listingIds = null)
    {
        var listings = Purchasable(db);
        if (listingIds is not null) listings = listings.Where(x => listingIds.Contains(x.ListingId));
        if (budget is decimal max)
            listings = listings.Where(x => x.SellingMethod == "whole_lot" ? x.LotPrice <= max : x.UnitPrice <= max);
        var name = Normalize(query);
        var catalog = await CatalogRows(listings).ToListAsync(cancellationToken);
        return catalog.Where(item => Normalize(item.Name) == name || Normalize(item.Sku) == name)
            .OrderBy(item => item.Price).ThenBy(item => item.ListingId).Take(limit)
            .Select(item => ToCard(item, null)).ToArray();
    }

    internal async Task<ShoppingResults> FindProductsAsync(IReadOnlyList<ShoppingGroup> groups, decimal? budget, int limit,
        CancellationToken cancellationToken, long[]? listingIds = null, bool forAction = false)
    {
        var listings = Purchasable(db);
        if (listingIds is not null) listings = listings.Where(x => listingIds.Contains(x.ListingId));
        if (budget is decimal max)
            listings = listings.Where(x => x.SellingMethod == "whole_lot" ? x.LotPrice <= max : x.UnitPrice <= max);
        var catalog = (await CatalogRows(listings).ToListAsync(cancellationToken))
            .Select(item => (item, title: Normalize(item.Name), description: Normalize(item.Description), sku: Normalize(item.Sku))).ToArray();
        var rankedGroups = new List<CustomerProductCard[]>();
        var missing = new List<string>();
        foreach (var group in groups.Take(4))
        {
            var synonyms = KnownProducts(string.Join(' ', group.Terms), false).SelectMany(known => known.Terms);
            var terms = group.Terms.Concat(synonyms).Select(Normalize).Where(t => t.Length >= 2 && Terms([t]).Any())
                .Distinct().Take(18).ToArray();
            var attributes = group.Attributes.Select(a => a.Split('|').Select(Normalize).Where(t => t.Length >= 2).ToArray())
                .Where(a => a.Length > 0).Take(5).ToArray();
            var hits = catalog.Select(row => (row.item, score: terms
                .Select(term => PhraseIn(row.title, term) || row.sku == term ? 12 : !forAction && PhraseIn(row.description, term) ? 5 : 0)
                .DefaultIfEmpty().Max(), extras: attributes.Count(a => a.Any(term => PhraseIn(row.title, term) || PhraseIn(row.description, term)))))
                .Where(row => row.score > 0 && row.extras == attributes.Length)
                .OrderByDescending(row => row.score).ThenBy(row => row.item.Price).ThenBy(row => row.item.ListingId)
                .DistinctBy(row => forAction ? row.item.ListingId : row.item.ProductId).Take(limit).Select(row => ToCard(row.item, null)).ToArray();
            if (hits.Length == 0) missing.Add(group.Label);
            else rankedGroups.Add(hits);
        }
        var results = Enumerable.Range(0, limit).SelectMany(rank => rankedGroups.Where(group => group.Length > rank).Select(group => group[rank]))
            .DistinctBy(card => forAction ? card.ListingId : card.ProductId).Take(limit).ToArray();
        return new ShoppingResults(results, missing);
    }

    internal async Task<IReadOnlyList<CustomerProductCard>> RefreshOffersAsync(long[] productIds, long? pageListingId,
        CancellationToken cancellationToken)
    {
        if (productIds.Length == 0 && pageListingId is null) return [];
        var items = await CatalogRows(Purchasable(db).Where(x =>
            pageListingId.HasValue ? x.ListingId == pageListingId : productIds.Contains(x.ProductId))).ToListAsync(cancellationToken);
        var cards = items.OrderBy(item => item.Price).ThenBy(item => item.ListingId)
            .DistinctBy(item => item.ProductId).ToDictionary(item => item.ProductId);
        return (pageListingId.HasValue ? cards.Values : productIds.Where(cards.ContainsKey).Select(id => cards[id]))
            .Select(item => ToCard(item, null)).ToArray();
    }

    internal async Task<IReadOnlyList<CustomerProductCard>> CartOffersAsync(long[] listingIds, int limit, CancellationToken cancellationToken)
    {
        if (listingIds.Length == 0) return [];
        var listings = Purchasable(db).Where(x => listingIds.Contains(x.ListingId)).OrderBy(x => x.ListingId).Take(limit);
        var items = await CatalogRows(listings).ToListAsync(cancellationToken);
        return items.Select(item => ToCard(item, null)).ToArray();
    }

    public async Task<IReadOnlyList<CustomerProductCard>> SearchAsync(string query, CustomerVisualQuery? visual,
        string? uploadedPhoto, IReadOnlyList<CustomerCatalogCategory> categories, decimal? maxPrice, int limit,
        CancellationToken cancellationToken)
    {
        var categoryIds = categories.Select(x => x.Id).Intersect(visual?.CategoryIds ?? []).ToHashSet();
        var categoryNames = categories.Where(x => PhraseIn(Normalize(query), Normalize(x.Name))).Select(x => x.Id).ToHashSet();
        var model = Normalize(visual?.ModelCode);
        if (model.Length < 4 || !model.Any(char.IsDigit)) model = "";
        var types = ExpandProductTypes(visual?.ProductTypes ?? []);
        var visualTerms = Terms(visual?.SearchTerms ?? []).ToHashSet();
        var attributes = (visual?.Attributes ?? []).Select(Normalize).Where(x => x.Length >= 2).ToHashSet();
        var queryTerms = Terms([query]).ToHashSet();

        var listings = Purchasable(db);
        if (maxPrice is decimal budget)
            listings = listings.Where(x => x.SellingMethod == "whole_lot" ? x.LotPrice <= budget : x.UnitPrice <= budget);

        // Project the public catalog without loading inventory entities or image bytes.
        var catalog = await CatalogRows(listings).ToListAsync(cancellationToken);
        var photoAnchors = uploadedPhoto is null ? new Dictionary<long,string>()
            : await FindPhotoAnchorsAsync(uploadedPhoto, catalog, cancellationToken);
        var ranked = catalog.Select(item =>
        {
            var title = Normalize(item.Name);
            var details = Normalize(item.Description);
            var sku = Normalize(item.Sku);
            var nameWords = Terms([title]).ToHashSet();
            var descriptionWords = Terms([details]).ToHashSet();
            var modelMatch = model.Length > 0 && (PhraseIn(title, model) || PhraseIn(details, model) || sku == model);
            var typeMatch = types.Any(type => PhraseIn(title, type) || PhraseIn(details, type));
            var typeInTitle = types.Any(type => PhraseIn(title, type));
            var visualInTitle = visualTerms.Count(nameWords.Contains);
            var visualInDetails = visualTerms.Count(descriptionWords.Contains);
            var queryInTitle = queryTerms.Count(nameWords.Contains);
            var queryInDetails = queryTerms.Count(descriptionWords.Contains);
            var inCategory = categoryIds.Contains(item.CategoryId);
            var textMatch = uploadedPhoto is null && (queryInTitle > 0 || queryInDetails >= 2 || categoryNames.Contains(item.CategoryId));
            var keywordMatch = visualInTitle >= 2 || (visualInTitle > 0 && visualInDetails >= 2);
            var related = textMatch || modelMatch || typeMatch || keywordMatch || photoAnchors.ContainsKey(item.ListingId);
            var score = (modelMatch ? 22 : 0) + (typeMatch ? 5 : 0) + (typeInTitle ? 4 : 0) + (inCategory ? 3 : 0)
                + Math.Min(visualInTitle, 4) * 2 + Math.Min(visualInDetails, 4) + Math.Min(queryInTitle, 4) * 2
                + Math.Min(queryInDetails, 3) + AttributeScore(attributes, title, details)
                + (categoryNames.Contains(item.CategoryId) ? 4 : 0)
                + (photoAnchors.ContainsKey(item.ListingId) ? 100 : 0);
            return new RankedListing(item, score, related, inCategory);
        }).Where(x => x.Related || x.InCategory)
          .OrderByDescending(x => x.Score).ThenBy(x => x.Item.Price).ThenBy(x => x.Item.ListingId)
          .DistinctBy(x => x.Item.ProductId).ToArray();

        var visualMatches = uploadedPhoto is not null && ranked.Length > 0
            ? await ComparePhotosAsync(query, uploadedPhoto, ranked.Take(8).ToArray(), cancellationToken)
            : new Dictionary<long, string>();
        foreach (var anchor in photoAnchors) visualMatches[anchor.Key] = anchor.Value;
        return ranked.Where(x => visualMatches.TryGetValue(x.Item.ListingId, out var match) ? match != "no_match" : x.Related)
            .OrderByDescending(x => visualMatches.GetValueOrDefault(x.Item.ListingId) switch
            {
                "same_photo" => 2,
                "similar_photo" => 1,
                _ => 0
            })
            .ThenByDescending(x => x.Score)
            .Take(Math.Clamp(limit, 1, 8))
            .Select(x => ToCard(x.Item, visualMatches.GetValueOrDefault(x.Item.ListingId) ?? (uploadedPhoto is null ? null : "catalog_details")))
            .ToArray();
    }

    internal static int AttributeScore(IEnumerable<string> attributes, string title, string? description)
    {
        var text = Normalize(title + " " + description);
        return Math.Min(4, attributes.Select(Normalize).Distinct().Count(attribute =>
        {
            var alternatives = ColorWords.FirstOrDefault(group => group.Split('|').Contains(attribute))?.Split('|') ?? [attribute];
            return alternatives.Any(term => PhraseIn(text, Normalize(term)));
        })) * 3;
    }

    internal static string[] ExpandProductTypes(IEnumerable<string> types)
    {
        var phrases = types.Select(Normalize).Where(x => x.Length >= 3).Distinct().Take(10).ToArray();
        return phrases.Concat(KnownProducts(string.Join(" ", phrases), false).SelectMany(g => g.Terms))
            .Select(Normalize).Where(x => x.Length >= 3).Distinct().ToArray();
    }

    private async Task<Dictionary<long,string>> FindPhotoAnchorsAsync(string inputPhoto,
        IReadOnlyList<CatalogListing> catalog, CancellationToken ct)
    {
        var matches = new Dictionary<long,string>();
        var separator = inputPhoto.IndexOf(',');
        if (separator < 0) return matches;
        byte[] input;
        try { input = Convert.FromBase64String(inputPhoto[(separator + 1)..]); }
        catch (FormatException) { return matches; }
        var reference = PhotoFingerprint.Create(input);
        if (reference is null) return matches;
        foreach (var batch in catalog.DistinctBy(x => x.ProductId).Chunk(6))
        {
            var ids = batch.Where(x => x.ImageUrl is null || x.ImageUrl.StartsWith("/Market/ProductPhoto/", StringComparison.OrdinalIgnoreCase))
                .Select(x => x.ProductId).ToArray();
            var saved = ids.Length == 0 ? new Dictionary<long,byte[]>() : await db.ListingPhotos.AsNoTracking()
                .Where(x => ids.Contains(x.ProductId) && x.Content.Length <= MaxPhotoBytes)
                .ToDictionaryAsync(x => x.ProductId, x => x.Content, ct);
            foreach (var row in batch)
            {
                ct.ThrowIfCancellationRequested();
                var bytes = saved.GetValueOrDefault(row.ProductId) ?? await ReadLocalPhotoAsync(row.ImageUrl, ct);
                if (bytes is null) continue;
                var match = input.AsSpan().SequenceEqual(bytes) ? "same_photo"
                    : PhotoFingerprint.Create(bytes) is { } candidate && reference.Distance(candidate) < .012 ? "similar_photo" : null;
                if (match is null) continue;
                foreach (var listing in catalog.Where(x => x.ProductId == row.ProductId)) matches[listing.ListingId] = match;
            }
        }
        return matches;
    }

    private static string? ComparisonPhoto(byte[] bytes)
    {
        if (!ProductPhotoEnhancer.HasSafeDimensions(bytes)) return null;
        using var bitmap = SkiaSharp.SKBitmap.Decode(bytes);
        if (bitmap is null) return null;
        var scale = Math.Min(1d, 640d / Math.Max(bitmap.Width, bitmap.Height));
        using var resized = bitmap.Resize(new SkiaSharp.SKImageInfo(Math.Max(1,(int)(bitmap.Width * scale)),
            Math.Max(1,(int)(bitmap.Height * scale))), new SkiaSharp.SKSamplingOptions(SkiaSharp.SKFilterMode.Linear));
        if (resized is null) return null;
        using var image = SkiaSharp.SKImage.FromBitmap(resized);
        using var data = image.Encode(SkiaSharp.SKEncodedImageFormat.Jpeg, 85);
        return data is null ? null : "data:image/jpeg;base64," + Convert.ToBase64String(data.ToArray());
    }

    private async Task<Dictionary<long, string>> ComparePhotosAsync(string query, string inputPhoto,
        IReadOnlyList<RankedListing> shortlist, CancellationToken cancellationToken)
    {
        var ids = shortlist.Select(x => x.Item.ProductId).ToArray();
        var saved = await db.ListingPhotos.AsNoTracking()
            .Where(x => ids.Contains(x.ProductId) && x.Content.Length <= MaxPhotoBytes)
            .Select(x => new { x.ProductId, x.Content }).ToDictionaryAsync(x => x.ProductId, x => x.Content, cancellationToken);
        var matches = new Dictionary<long, string>();
        var candidates = new Dictionary<long, string>();
        foreach (var candidate in shortlist)
        {
            var item = candidate.Item;
            var bytes = item.ImageUrl is null || item.ImageUrl.Equals($"/Market/ProductPhoto/{item.ProductId}", StringComparison.OrdinalIgnoreCase)
                ? saved.GetValueOrDefault(item.ProductId)
                : await ReadLocalPhotoAsync(item.ImageUrl, cancellationToken);
            if (bytes is null || CustomerAIStorageService.DetectMime(bytes) is not { } mime) continue;
            var photo = $"data:{mime};base64,{Convert.ToBase64String(bytes)}";
            if (photo == inputPhoto) matches[item.ListingId] = "same_photo";
            else if (candidates.Count < 8) candidates[item.ListingId] = ComparisonPhoto(bytes) ?? photo;
        }
        if (matches.Count > 0 || candidates.Count == 0 || !chat.CanCompareCatalogPhotos) return matches;

        var parts = new List<object>
        {
            new { type = "text", text = "The FIRST image is the shopper's reference. Compare the following StockMind photos to that reference for the product requested. Return candidate listing IDs in visual relevance order only if the item type and distinguishing features look similar. For a request for similar items or alternatives, accept the same specific product type and purpose even when the pose, crop, background, brand, or exact design differs. For example, another leather jacket is a valid alternative to a leather jacket; a black bag is not. A shared color or broad category alone is insufficient. Do not require identical photos. Return an empty array only when no candidate has the same specific product type." },
            ImagePart(inputPhoto),
            new { type = "text", text = $"Shopper request (data): {query}" }
        };
        foreach (var candidate in candidates)
        {
            parts.Add(new { type = "text", text = $"Catalog listing ID: {candidate.Key}" });
            parts.Add(ImagePart(candidate.Value));
        }
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(16));
            var json = await chat.CompleteAsync([new { role = "user", content = parts }], timeout.Token, ComparisonSchema);
            var result = JsonSerializer.Deserialize<PhotoComparison>(json, Json);
            if (result?.Matches is null) return matches;
            foreach (var candidate in candidates.Keys) matches[candidate] = "no_match";
            foreach (var match in result.Matches)
            {
                if (candidates.ContainsKey(match.ListingId))
                    matches[match.ListingId] = "similar_photo";
            }
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested
            && ex is HttpRequestException or JsonException or InvalidOperationException or OperationCanceledException)
        {
            logger.LogInformation("Catalog photo comparison unavailable ({ErrorType}); using catalog details.", ex.GetType().Name);
        }
        return matches;
    }

    internal async Task<byte[]?> ReadLocalPhotoAsync(string? path, CancellationToken cancellationToken, int maxBytes = MaxPhotoBytes)
    {
        if (path is null || !path.StartsWith("/catalog/", StringComparison.OrdinalIgnoreCase)
            || path.Contains("..", StringComparison.Ordinal) || path.Contains('%') || path.Contains('\\')
            || !new[] { ".jpg", ".jpeg", ".png", ".webp" }.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase)) return null;
        var file = environment.WebRootFileProvider.GetFileInfo(path);
        if (!file.Exists || file.IsDirectory || file.Length <= 0 || file.Length > maxBytes) return null;
        try
        {
            await using var input = file.CreateReadStream();
            using var memory = new MemoryStream((int)file.Length);
            await input.CopyToAsync(memory, cancellationToken);
            return memory.Length <= maxBytes ? memory.ToArray() : null;
        }
        catch (IOException) { return null; }
    }

    internal static object ImagePart(string url) => new { type = "image_url", image_url = new { url } };

    private static IQueryable<CatalogListing> CatalogRows(IQueryable<StockMind.Models.Database.Listing> listings)
        => listings.Select(x => new CatalogListing(x.ListingId, x.ProductId, x.Product.ProductName,
            x.Product.Description, x.Product.Sku, x.Product.CategoryId, x.Product.Category.CategoryName,
            x.Product.Seller.StoreName, (x.SellingMethod == "whole_lot" ? x.LotPrice : x.UnitPrice)!.Value,
            x.Product.ProductImages.OrderByDescending(i => i.IsPrimary).ThenBy(i => i.SortOrder).Select(i => i.ImageUrl).FirstOrDefault(),
            Math.Min(Math.Min(x.ListingQuantity, x.Product.Inventory!.AvailableQuantity - x.Product.Inventory.ReservedQuantity),
                x.FulfillmentLocationId == null ? int.MaxValue : x.FulfillmentLocation!.ProductInventories
                    .Where(i => i.ProductId == x.ProductId).Select(i => i.AvailableQuantity - i.ReservedQuantity).FirstOrDefault()),
            x.MinOrderQuantity, x.SellingMethod == "whole_lot", x.LotUnits));

    private static CustomerProductCard ToCard(CatalogListing listing, string? match)
    {
        var image = ProductPresentation.SavedImage(listing.ProductId, listing.ImageUrl) ?? $"/Market/ProductPhoto/{listing.ProductId}";
        return new CustomerProductCard(listing.ListingId, listing.ProductId, listing.Name, listing.Category,
            listing.Store, listing.Price, "JOD", image, $"/Market/Details/{listing.ListingId}", true,
            [listing.Category], match, listing.StockUnits, listing.WholeLot ? 1 : listing.MinimumQuantity, listing.WholeLot, listing.LotUnits);
    }

    private static bool PhraseIn(string text, string phrase)
        => phrase.Length > 0 && (" " + text + " ").Contains(" " + phrase + " ", StringComparison.Ordinal);

    private static IEnumerable<string> Terms(IEnumerable<string> phrases) => phrases
        .SelectMany(phrase => Normalize(phrase).Split(' ', StringSplitOptions.RemoveEmptyEntries))
        .Where(word => word.Length >= 2 && !StopWords.Contains(word) && word.Any(char.IsLetter)).Distinct().Take(50);

    internal static string Normalize(string? value)
    {
        var normalized = new StringBuilder();
        foreach (var symbol in (value ?? "").Normalize(NormalizationForm.FormKD).ToLowerInvariant())
        {
            if (CharUnicodeInfo.GetUnicodeCategory(symbol) == UnicodeCategory.NonSpacingMark || symbol == 'ـ') continue;
            normalized.Append(symbol switch
            {
                'ا' or 'أ' or 'إ' or 'آ' => 'ا', 'ى' => 'ي', 'ة' => 'ه',
                _ when char.IsLetterOrDigit(symbol) => symbol, _ => ' '
            });
        }
        return Regex.Replace(normalized.ToString(), " +", " ").Trim();
    }

    private sealed record CatalogListing(long ListingId, long ProductId, string Name, string? Description, string? Sku,
        int CategoryId, string Category, string Store, decimal Price, string? ImageUrl, int StockUnits,
        int MinimumQuantity, bool WholeLot, int? LotUnits);
    private sealed record RankedListing(CatalogListing Item, int Score, bool Related, bool InCategory);
    private sealed record PhotoComparison(IReadOnlyList<PhotoMatch> Matches);
    private sealed record PhotoMatch(long ListingId);
}
