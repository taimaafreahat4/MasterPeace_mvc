using Microsoft.EntityFrameworkCore;
using StockMind.Models;
using StockMind.Models.Database;
using System.Text.RegularExpressions;
using static StockMind.Services.CustomerProductSearchService;

namespace StockMind.Services;

internal static class MarketplaceSearch
{
    private static readonly string[] Synonyms =
    [
        "accessories|accessory|اكسسوارات|اكسسوار|اكسسورات|اكسسوارت|اكسسوارز|اكسوارات|اكسوار",
        "jewelry|jewellery|مجوهرات|مجوهره|حلي", "bracelet|bracelets|سوار|اساور|اسواره|اسوره",
        "necklace|necklaces|عقد|عقود|سلسله|سلاسل|قلاده", "ring|rings|خاتم|خواتم", "earring|earrings|حلق|حلقان|اقراط",
        "clothing|clothes|apparel|ملابس|البسه|اواعي|ازياء", "shirt|shirts|قميص|قمصان",
        "jeans|denim|جينز|دينيم", "pants|trousers|بنطلون|بناطيل", "coat|coats|معطف|معاطف|جاكيت|جاكيتات",
        "women|women s|نسائي|نسائيه|نساء|حريمي", "men|men s|رجال|رجالي|رجاليه",
        "kids|children|اطفال|ولادي", "toys|toy|لعبه|العاب", "baby|infant|رضيع|رضع|بيبي",
        "electronics|الكترونيات|الكترونيه", "phone|phones|mobile|هواتف|هاتف|جوال|موبايل|تلفون",
        "case|cover|كفر|غطاء", "charger|chargers|شاحن|شواحن", "bluetooth|بلوتوث", "wireless|لاسلكي|لاسلكيه",
        "kitchen|مطبخ|مطابخ", "home|household|منزل|بيت|منزليه", "kettle|غلايه|ابريق",
        "beauty|جمال|تجميل", "makeup|مكياج|ميكاب", "lip|lipstick|روج|احمر شفاه",
        "notebook|notebooks|دفتر|دفاتر", "office|مكتب|مكتبيه", "sports|sport|رياضه|رياضيه",
        "car|cars|automotive|سياره|سيارات", "bottle|bottles|قاروره|عبوه|زجاجه",
        "gold|golden|ذهب|ذهبيه|ذهبي", "silver|فضه|فضيه|فضي", "pink|وردي|ورديه|زهري|زهريه"
    ];

    // Strip the Arabic definite article consistently from catalog text and user queries.
    private static string Canonical(string? text) =>
        Regex.Replace(Normalize(text), @"\bال(?=[\u0621-\u064A]{2,})", "");

    internal static async Task<long[]> MatchAsync(IQueryable<Listing> listings, IReadOnlyList<Category> categories,
        string query, CancellationToken ct)
    {
        var phrase = Canonical(query);
        if (phrase.Length == 0) return [];
        var names = categories.ToDictionary(c => c.CategoryId, c =>
        {
            var department = MarketplaceCatalog.Find(c.CategoryName);
            return Canonical(c.CategoryName + " " + department?.Arabic);
        });
        // A department query includes its children, even when none of their titles contain its name.
        var categoryTerms = Synonyms.Select(line => line.Split('|').Select(Canonical).ToArray())
            .Where(group => group.Contains(phrase)).SelectMany(g => g).Append(phrase).ToHashSet();
        var categoryMatches = categories.Where(c => categoryTerms.Contains(Canonical(c.CategoryName))
            || categoryTerms.Contains(Canonical(MarketplaceCatalog.Find(c.CategoryName)?.Arabic))).ToArray();
        if (categoryMatches.Length > 0)
        {
            var ids = categoryMatches.SelectMany(c => CategoryTree.Descendants(categories, c.CategoryId)).Distinct().ToArray();
            return await listings.Where(l => ids.Contains(l.Product.CategoryId)).Select(l => l.ListingId).ToArrayAsync(ct);
        }
        var alternatives = KnownProducts(phrase, false).Select(g => g.Terms.Select(Canonical).ToArray())
            .Concat(Synonyms.Concat(ColorWords).Select(line => line.Split('|').Select(Canonical).ToArray()))
            .Where(group => group.Any(word => (" " + phrase + " ").Contains(" " + word + " "))).ToArray();
        var terms = phrase.Split(' ').Where(t => t is not ("بدي" or "ابحث" or "عن" or "من" or "في" or "and" or "for"))
            .Select(t => alternatives.Where(g => g.Contains(t)).SelectMany(g => g).Append(t).Distinct().ToArray()).ToArray();
        var rows = await listings.Select(l => new { l.ListingId, l.Product.ProductName, l.Product.CategoryId,
            l.Product.Description, l.Product.Seller.StoreName, l.Product.Sku }).ToListAsync(ct);
        var categoryText = new Dictionary<int, string>();
        foreach (var root in categories)
            foreach (var id in CategoryTree.Descendants(categories, root.CategoryId))
                categoryText[id] = categoryText.GetValueOrDefault(id) + " " + names[root.CategoryId];
        return rows.Where(row =>
        {
            var haystack = $" {Canonical(row.ProductName)} {Canonical(row.StoreName)} {Canonical(row.Sku)} {Canonical(row.Description)} {categoryText.GetValueOrDefault(row.CategoryId)} ";
            return haystack.Contains(phrase) || terms.Length > 0 && terms.All(group => group.Any(word =>
                word.Length >= 2 && (haystack.Contains(" " + word + " ") || word.Length >= 4 && haystack.Contains(" " + word))));
        }).Select(r => r.ListingId).ToArray();
    }
}
