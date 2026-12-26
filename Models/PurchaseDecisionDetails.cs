using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using StockMind.Services;

namespace StockMind.Models;

public enum PurchaseChannel { InStore = 1, StockMind = 2 }
public enum PurchaseConfidence { Low, Medium, High }
public enum PurchaseVerdict { Buy, TrialOrder, Wait, DoNotBuy }
public enum PurchaseReason { Margin, Deadline, ExistingStock, AcceptedStock, SlowOrder, Minimum, Budget, Early, Expiry, MissingDemand, Trial, Ready, TrialMargin }
public enum PurchasePaceSource { None, Equivalent, Category, Comparable, Traffic }

public sealed class PurchasePlanningInput
{
    [Required] public PurchaseChannel? Channel { get; set; }
    [Required, Range(0, 100000)] public decimal? InboundTotal { get; set; }
    [Range(0, 100000)] public decimal? CustomsTotal { get; set; }
    [Range(0, 100000)] public decimal? TaxesTotal { get; set; }
    [Range(0, 100000)] public decimal? PackagingTotal { get; set; }
    [Range(0, 100)] public decimal? QuantityDiscountPercent { get; set; }
    // Read historical analyses whose JSON used the former per-unit property name.
    [JsonPropertyName("inboundPerUnit"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? LegacyInboundPerUnit { get => null; init { if (!InboundTotal.HasValue) InboundTotal = value; } }
    [Range(0, 100000)] public decimal? DeliveryPerUnit { get; set; }
    [Range(0, 365)] public int? DeliveryDays { get; set; }
    [Required, Range(0, 100)] public decimal? ReturnRatePercent { get; set; } = 5;
    [Range(0, 100000000)] public decimal? BuyingBudget { get; set; }
    [StringLength(100)] public string? CustomerCity { get; set; }
    [Range(0.01, 100000)] public decimal? LocalComparablePrice { get; set; }
    [Range(0, 1000000)] public int? DailyProductViews { get; set; }
    [Range(0, 100)] public decimal? ConversionPercent { get; set; }
    [Range(1, 5)] public int? SupplierRating { get; set; }
    [Range(0, 100)] public decimal? SupplierOnTimePercent { get; set; }
    [Range(0, 3650)] public int? ShelfDaysOnArrival { get; set; }

    [Range(1, 100000)] public int? MinimumOrderQuantity { get; set; }
    public string PaymentTerms { get; set; } = "Advance";
    [Range(0,365)] public int? PaymentDelayDays { get; set; }
    [Range(0,100000000)] public decimal? CashInSlowStock { get; set; }
    public string ChannelLabel => Channel == PurchaseChannel.StockMind ? "Online · Stock Mind" : "Physical shop";
}

public sealed record PurchaseSalesSample(int Orders90, int Orders30, long Units90, long Units30, int Products90);
public sealed record PurchaseMarketOffer(long ListingId, decimal UnitPrice, decimal LotPrice, int LotUnits);
public sealed record PurchaseMarketSnapshot(int Sellers, int? LocalSellers, decimal? MedianPrice,
    decimal? LocalMedianPrice, int? SellersBelowQuote, int? LocalSellersBelowQuote, PurchaseMarketOffer? CheaperLot);
public sealed record PurchaseEvidenceSnapshot(PurchaseSalesSample? Equivalent, string? Area, PurchaseMarketSnapshot Market);

public sealed record PurchaseEconomics(decimal LandedUnitCost, decimal InboundShipmentCost,
    decimal InboundPerUnit, decimal UpfrontOrderCost, decimal PlatformRatePercent,
    decimal PlatformFeePerUnit, decimal ReturnReservePerUnit, decimal DeliveryPerUnit, decimal ProceedsPerSale,
    decimal NetPerUnit, decimal MarginPercent, decimal? CapitalSharePercent);

public sealed record PurchaseDecisionDetails(PurchasePlanningInput Inputs, PurchaseEvidenceSnapshot Evidence,
    PurchaseEconomics Economics, PurchaseConfidence Confidence, string DemandSource, int? EvidenceOrders,
    decimal? DailyPace, decimal? PlannedSaleDays, decimal? SuggestedSaleDays,
    decimal? TrendPercent, decimal? MarketPrice, string MarketPriceSource,
    IReadOnlyList<PurchaseFitFactor> Reasons)
{
    public int? UncommittedUnits { get; init; }
    public PurchaseSnapshot? Snapshot { get; init; }
    public const string Disclaimer = "This is an advisory analysis and does not guarantee sales.";
}

public sealed record PurchaseSnapshot(int EngineVersion, PurchaseQuoteTotals Totals, PurchaseVerdict Verdict,
    PurchaseReason Reason, int RecommendedUnits, decimal? RecommendedCost, PurchasePaceSource PaceSource,
    decimal? ComparedPace, bool PaceConflict, int? DailyTraffic, decimal? ConversionPercent, bool UsesDefaultConversion,
    int SellingDays, DateOnly CustomerArrival, DateOnly? OrderLaterOn)
{
    public string? ExplanationEnglish { get; init; }
    public string? ExplanationArabic { get; init; }
}

public sealed class PurchaseOutcomeForm
{
    [Required, Range(0, 1000000)] public int? BoughtUnits { get; set; }
    [Required, Range(0, 1000000)] public int? SoldUnits { get; set; }
    public DateOnly? PurchasedOn { get; set; }
}

public sealed record PurchaseOutcomeLog(int BoughtUnits, int SoldUnits, DateOnly? PurchasedOn, DateOnly ObservedOn)
{
    public string Status => BoughtUnits == 0 ? "Not purchased"
        : SoldUnits == BoughtUnits ? "Sold through"
        : PurchasedOn is DateOnly date && ObservedOn.DayNumber - date.DayNumber >= 60
            && SoldUnits * 2 < BoughtUnits ? "Slow-moving" : "Still selling";
}
