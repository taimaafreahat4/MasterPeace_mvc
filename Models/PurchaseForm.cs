using System.ComponentModel.DataAnnotations;
using StockMind.Services;

namespace StockMind.Models;

public sealed class PurchaseForm : PurchaseQuoteInput
{
    [Required, StringLength(200)] public string ProductName { get; set; } = "";
    public int CategoryId { get; set; }

    public long? LocationId { get; set; }
    public bool SeasonalProduct { get; set; }
    public bool ProductExpires { get; set; }
    [StringLength(80)] public string? MapCoordinates { get; set; }
    public PurchaseSeason? TargetSellingSeason { get; set; }
    public DateOnly? NeededBy { get; set; }
    public long? SubstituteProductId { get; set; }
    [StringLength(120)] public string? ComparableProduct { get; set; }
    [Range(0, 1000000)] public int? ComparableUnitsSold30Days { get; set; }
    [Range(0, 1000000)] public int? ConfirmedCustomerUnits { get; set; }
    [Range(0, 1000000)] public int? VisitorsPerDay { get; set; }
    [Range(0, 365)] public int SupplierLeadTimeDays { get; set; } = 14;
    public IFormFile? Photo { get; set; }
}

