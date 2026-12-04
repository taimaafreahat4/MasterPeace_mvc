namespace StockMind.Models.Database;

/// <summary>A seller-owned warehouse, shop, or other stock location.</summary>
public sealed class SellerLocation
{
    public long LocationId { get; set; }
    public long SellerId { get; set; }
    public string Name { get; set; } = "";
    public string? City { get; set; }
    public string? Country { get; set; }
    public string? Address { get; set; }
    public bool IsPrimary { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }

    public SellerProfile Seller { get; set; } = null!;
    public ICollection<ProductLocationInventory> ProductInventories { get; set; } = new List<ProductLocationInventory>();
    public ICollection<InventoryMovement> InventoryMovements { get; set; } = new List<InventoryMovement>();
    public ICollection<OrderItem> FulfilledOrderItems { get; set; } = new List<OrderItem>();
}
