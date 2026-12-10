namespace StockMind.Models.Database;

/// <summary>Physical stock for one seller product at one seller-owned location.</summary>
public sealed class ProductLocationInventory
{
    public long ProductLocationInventoryId { get; set; }
    public long ProductId { get; set; }
    public long LocationId { get; set; }
    public int AvailableQuantity { get; set; }
    public int ReservedQuantity { get; set; }
    public int IncomingQuantity { get; set; }
    public DateTime LastUpdated { get; set; }
    public byte[] RowVersion { get; set; } = [];

    public Product Product { get; set; } = null!;
    public SellerLocation Location { get; set; } = null!;
}
