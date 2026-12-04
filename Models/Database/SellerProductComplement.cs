namespace StockMind.Models.Database;

/// <summary>A seller-confirmed compatible product pair. Product names alone never create this relation.</summary>
public sealed class SellerProductComplement
{
    public long ComplementId { get; set; }
    public long SellerId { get; set; }
    public long ProductId { get; set; }
    public long ComplementProductId { get; set; }
    public int ProductUnitsPerBundle { get; set; } = 1;
    public int ComplementUnitsPerBundle { get; set; } = 1;
    public string ConfirmedReason { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }

    public SellerProfile Seller { get; set; } = null!;
    public Product Product { get; set; } = null!;
    public Product ComplementProduct { get; set; } = null!;
}
