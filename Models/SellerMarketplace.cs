using StockMind.Models.Database;

namespace StockMind.Models;

public sealed record SellerMarketplace(SellerProfile Seller, IReadOnlyList<Category> Categories,
    IReadOnlyList<SellerListingCard> Listings, ProductForm? Form, string? Query, int Category, string? Offer,
    string? StoreCategory, string? CurrentPhoto, Category? ProductCategory, bool OtherStores, string? Status);

public sealed record SellerListingCard(Listing Listing, int StoreUnits, int AvailableUnits)
{
    public bool OutOfStock => AvailableUnits < (Listing.SellingMethod == "whole_lot"
        ? Math.Max(1, Listing.LotUnits ?? 1) : Math.Max(1, Listing.MinOrderQuantity));
}

public sealed class ListingPhoto
{
    public long ProductId { get; set; }
    public byte[] Content { get; set; } = [];
    public string ContentType { get; set; } = "";
}
