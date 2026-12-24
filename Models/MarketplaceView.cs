using StockMind.Models.Database;

namespace StockMind.Models;

public sealed class MarketplaceFilters
{
    public string? Q { get; set; }
    public string? Photo { get; set; }
    public int? Category { get; set; }
    public string? Offer { get; set; }
    public decimal? MinPrice { get; set; }
    public decimal? MaxPrice { get; set; }
    public int? MinStock { get; set; }
    public decimal? Rating { get; set; }
    public string? City { get; set; }
    public string Sort { get; set; } = "recommended";
    public bool Trends { get; set; }
    public int Page { get; set; } = 1;
}

public sealed record MarketCategory(int Id, string Name, int Count, int? ParentId = null);
public sealed record MarketCity(string Name, int Count);
public sealed record MarketSellerRating(decimal Average, int Count);
public sealed record MarketCard(Listing Listing, int AvailableUnits, MarketSellerRating? Rating);

public sealed record MarketplaceView(
    MarketplaceFilters Filters,
    IReadOnlyList<MarketCategory> Categories,
    MarketCategory? SelectedCategory,
    IReadOnlyList<MarketCity> Cities,
    IReadOnlyList<MarketCard> Listings,
    IReadOnlySet<long> Favorites,
    IReadOnlyDictionary<string, int> OfferCounts,
    IReadOnlyDictionary<decimal, int> RatingCounts,
    int CategoryCount,
    int ResultCount,
    int PageCount);
