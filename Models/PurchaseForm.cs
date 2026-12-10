using System.ComponentModel.DataAnnotations;

namespace StockMind.Models;

public sealed class PurchaseForm
{
    [Required, StringLength(200)] public string ProductName { get; set; } = "";
    public int CategoryId { get; set; }
    [Range(1, 100000)] public int Quantity { get; set; } = 1;
    [Range(0.01, 100000)] public decimal UnitCost { get; set; }
    [Range(0.01, 100000)] public decimal SellingPrice { get; set; }

    [StringLength(40)] public string? StoreType { get; set; }
    [StringLength(60)] public string? TargetCustomers { get; set; }
    [StringLength(15)] public string? Season { get; set; }
    public long? LocationId { get; set; }
    [StringLength(80)] public string? MapCoordinates { get; set; }
    public PurchaseSeason? TargetSellingSeason { get; set; }
    public DateOnly? NeededBy { get; set; }
    public long? SubstituteProductId { get; set; }
    public bool CustomerAcceptsSubstitute { get; set; }
    [StringLength(120)] public string? ComparableProduct { get; set; }
    [Range(0, 1000000)] public int? ComparableUnitsSold30Days { get; set; }
    [Range(0, 1000000)] public int? ConfirmedCustomerUnits { get; set; }
    [Range(0, 1000000)] public int? VisitorsPerDay { get; set; }
    [Range(1, 365)] public int SupplierLeadTimeDays { get; set; } = 14;
    public IFormFile? Photo { get; set; }
    public PurchasePlanningInput Planning { get; set; } = new();
}

