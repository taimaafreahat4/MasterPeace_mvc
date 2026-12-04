namespace StockMind.Models.Database;

/// <summary>A private, unpublished bundle draft holding component stock until cancelled or listed.</summary>
public sealed class SellerBundleDraft
{
    public long BundleDraftId { get; set; }
    public long SellerId { get; set; }
    public long ProductId { get; set; }
    public long ComplementProductId { get; set; }
    public long LocationId { get; set; }
    public int Quantity { get; set; }
    public int ProductUnitsPerBundle { get; set; }
    public int ComplementUnitsPerBundle { get; set; }
    public decimal BundlePrice { get; set; }
    public string ConfirmedReason { get; set; } = "";
    public string Status { get; set; } = "draft";
    public DateTime CreatedAt { get; set; }

    public SellerProfile Seller { get; set; } = null!;
    public Product Product { get; set; } = null!;
    public Product ComplementProduct { get; set; } = null!;
    public SellerLocation Location { get; set; } = null!;
}
