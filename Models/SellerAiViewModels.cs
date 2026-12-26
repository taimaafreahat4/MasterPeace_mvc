using StockMind.Models.Database;

namespace StockMind.Models;

public sealed record SellerLocationOption(long LocationId, string Name, string? City, bool IsPrimary, bool IsActive);

public sealed record DemandForecastStockRow(
    long? LocationId, string LocationName, int Available, int Reserved, int Incoming,
    int? SalesLast30Days, int? ForecastMidpoint, string SalesStatus);

public sealed record DemandForecastHistoryPoint(DateTime StartUtc, DateTime EndUtc, string Label, int DeliveredUnits);

public sealed record DemandForecastAiInsight(string ExecutiveSummary, string SalesInterpretation,
    string InventoryAdvice, IReadOnlyList<string> KeyActions, string DataLimitations, string Confidence);

public sealed record DemandForecastReport(
    long ProductId, string ProductName, string? Sku, string Category, int HorizonDays,
    long? SelectedLocationId, string ScopeName, DateTime WindowStartUtc, DateTime RefreshedAtUtc,
    int Available, int Reserved, int Incoming, int? SalesLast30Days, int? ForecastLow,
    int? ForecastMidpoint, int? ForecastHigh, bool HasSalesEvidence, string EvidenceMessage,
    string SalesDateBasis, IReadOnlyList<DemandForecastStockRow> Locations,
    IReadOnlyList<DemandForecastHistoryPoint> SalesHistory)
{
    public bool IncludesTestDeliveries { get; init; }
    public StockMind.Services.ForecastStatisticalResult? Statistics { get; init; }
    public StockMind.Services.ForecastFactorSelection? SelectedFactors { get; init; }
    public bool IsSimilarItemEstimate { get; init; }
}

public sealed record SellerProductOption(long ProductId, string Name, string? Sku, int CategoryId, string Category);

public sealed record DemandForecastPageModel(
    IReadOnlyList<SellerProductOption> Products,
    IReadOnlyList<SellerLocationOption> Locations,
    long? ProductId,
    long? LocationId,
    int HorizonDays,
    DemandForecastReport? Report);

public sealed class SellerLocationSetupForm
{
    [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.StringLength(120)]
    public string Name { get; set; } = "";
    [System.ComponentModel.DataAnnotations.StringLength(100)] public string? City { get; set; }
    [System.ComponentModel.DataAnnotations.StringLength(100)] public string? Country { get; set; }
    [System.ComponentModel.DataAnnotations.StringLength(250)] public string? Address { get; set; }
    [System.ComponentModel.DataAnnotations.StringLength(120)] public string? SecondLocationName { get; set; }
    [System.ComponentModel.DataAnnotations.StringLength(100)] public string? SecondCity { get; set; }
}

public sealed record SellerLocationStockRow(long ProductId, string ProductName, string? Sku,
    long LocationId, string LocationName, int Available, int Reserved, int Incoming);

public sealed record SellerLocationPageModel(IReadOnlyList<SellerLocationOption> Locations,
    IReadOnlyList<SellerLocationStockRow> Stock, IReadOnlyList<SellerProductOption> Products,
    SellerLocationSetupForm Setup, bool NeedsSetup);

public sealed record RecommendationInventoryItem(long ProductId, string Name, string? Sku,
    int Available, int Reserved, int Incoming, int? Sales30Days, int? Forecast30Days, string Evidence);

public sealed record SellerComplementOption(long ComplementId, long ComplementProductId,
    string ProductName, int UnitsPerBundle, int ComplementUnitsPerBundle, string Reason,
    int AvailableAtLocation, int ReservedAtLocation, int SuggestedBundleQuantity, int? Sales30Days);

public sealed record SellerBundleDraftOption(long BundleDraftId, string ProductName,
    string ComplementProductName, string LocationName, int Quantity, decimal BundlePrice,
    int ProductUnitsPerBundle, int ComplementUnitsPerBundle, string Status);

public sealed record StoreBundleSuggestion(long ProductId, string ProductName, long CompanionId, string CompanionName,
    long LocationId, string LocationName, int Quantity, int ProductFree, int CompanionFree,
    int ProductDelivered, int CompanionDelivered, string Reason, long? ConfirmedPairId)
{
    public int ProductUnitsPerBundle { get; init; } = 1;
    public int CompanionUnitsPerBundle { get; init; } = 1;
    public BundlePricing Pricing { get; init; } = new(null, null, null, null, null);
}

public sealed record BundlePricing(decimal? ProductUnitPrice, decimal? CompanionUnitPrice,
    decimal? SeparateTotal, decimal? CombinedCost, decimal? SuggestedPrice)
{
    public static BundlePricing Calculate(decimal? productPrice, int productUnits, decimal? productCost,
        decimal? companionPrice, int companionUnits, decimal? companionCost)
    {
        var separateTotal = productPrice * productUnits + companionPrice * companionUnits;
        var combinedCost = productCost * productUnits + companionCost * companionUnits;
        var knownCost = (productCost ?? 0) * productUnits + (companionCost ?? 0) * companionUnits;
        var suggestedPrice = separateTotal is decimal total
            ? Math.Max(knownCost, total - Math.Min(1m, total * 0.05m))
            : combinedCost;
        return new(productPrice, companionPrice, separateTotal, combinedCost,
            suggestedPrice is >= 0.01m and <= BundleReviewForm.MaximumPrice
                ? decimal.Round(suggestedPrice.Value, 2)
                : null);
    }
}

public sealed record RecommendationStockIdea(long ProductId, string ProductName, long LocationId, string LocationName,
    int Quantity, int SourceFree, int SourceDelivered, int KeepForSales, long? TargetId = null,
    string? TargetName = null, int TargetFree = 0, int TargetDelivered = 0, int TargetIncoming = 0);

public sealed record RecommendationImpact(string Label, long Units, long PricedUnits, decimal Cost);

public sealed record RecommendationActivity(string Name, string Detail, string Type, long Quantity, string Status,
    long? BundleDraftId = null, bool CanSubmit = false);

public sealed record RecommendationCenterPageModel(
    IReadOnlyList<RecommendationInventoryItem> Inventory,
    IReadOnlyList<SellerProductOption> Products,
    IReadOnlyList<SellerLocationOption> Locations,
    IReadOnlyList<SellerComplementOption> BundleOptions,
    IReadOnlyList<SellerBundleDraftOption> BundleDrafts,
    long? ProductId, long? LocationId, DemandForecastReport? Forecast,
    int SourceReserve, int SuggestedTransferQuantity, long? TransferTargetId,
    string? TransferReason, int SuggestedBundleQuantity, int SuggestedBulkQuantity,
    bool HasLocations)
{
    public IReadOnlyList<StoreBundleSuggestion> CatalogBundles { get; init; } = [];
    public int CatalogProductsScanned { get; init; }
    public string? CatalogBundleMessage { get; init; }
    public DateTime? CatalogScannedAt { get; init; }
    public IReadOnlyList<RecommendationStockIdea> StockIdeas { get; init; } = [];
    public IReadOnlyList<RecommendationImpact> Impact { get; init; } = [];
    public IReadOnlyList<RecommendationActivity> Activity { get; init; } = [];
    public IReadOnlyDictionary<long, string?> ProductPhotos { get; init; } = new Dictionary<long, string?>();
    public bool HasDemoCatalog { get; init; }
    public bool IncludesSimulatedSales { get; init; }
}

public sealed class SellerProductComplementForm
{
    [System.ComponentModel.DataAnnotations.Range(1, long.MaxValue)] public long ProductId { get; set; }
    [System.ComponentModel.DataAnnotations.Range(1, long.MaxValue)] public long ComplementProductId { get; set; }
    [System.ComponentModel.DataAnnotations.Range(1, 100)] public int ProductUnitsPerBundle { get; set; } = 1;
    [System.ComponentModel.DataAnnotations.Range(1, 100)] public int ComplementUnitsPerBundle { get; set; } = 1;
    [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.StringLength(500, MinimumLength = 12)]
    public string ConfirmedReason { get; set; } = "";
}

public sealed record SellerProductComplementsPage(IReadOnlyList<SellerProductOption> Products,
    IReadOnlyList<SellerProductComplement> Complements, SellerProductComplementForm Form);

public sealed class TransferReviewForm
{
    public long ProductId { get; set; }
    public long SourceLocationId { get; set; }
    public long TargetLocationId { get; set; }
    [System.ComponentModel.DataAnnotations.Range(1, 1000000)] public int Quantity { get; set; }
}

public sealed record TransferReviewPage(string ProductName, string SourceName, string TargetName,
    int SourceAvailable, int SourceReserved, int TargetAvailable, int TargetReserved, TransferReviewForm Form);

public sealed class BundleReviewForm
{
    public const int MaximumPrice = 100_000;
    public long ComplementId { get; set; }
    public long LocationId { get; set; }
    [System.ComponentModel.DataAnnotations.Range(1, 100000)] public int Quantity { get; set; }
    [System.ComponentModel.DataAnnotations.Range(0.01, MaximumPrice)] public decimal BundlePrice { get; set; }
}

public sealed record BundleReviewPage(string ProductName, string ComplementName, string LocationName,
    int ProductAvailable, int ProductReserved, int ComplementAvailable, int ComplementReserved,
    int ProductUnitsPerBundle, int ComplementUnitsPerBundle, string ConfirmedReason,
    BundlePricing Pricing, BundleReviewForm Form)
{
    public string? ProductPhotoUrl { get; init; }
    public string? ComplementPhotoUrl { get; init; }
    public int? MaximumBundles { get; init; }
}

public sealed class BulkListingReviewForm
{
    public long ProductId { get; set; }
    public long LocationId { get; set; }
    [System.ComponentModel.DataAnnotations.Range(1, 1000000)] public int Quantity { get; set; }
    [System.ComponentModel.DataAnnotations.Range(0.01, 100000)] public decimal LotPrice { get; set; }
}

public sealed record BulkListingReviewPage(string ProductName, string LocationName, int Available,
    int Reserved, int SuggestedQuantity, decimal? CurrentUnitPrice, BulkListingReviewForm Form);
