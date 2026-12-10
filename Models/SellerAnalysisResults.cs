using System.Text.Json;

namespace StockMind.Models;

public sealed record SellerAnalysisSummary(long Id, string Name, string? Action, string? Outcome = null);

public sealed record PurchaseScenario(string? Season, string? SimilarSales, int? SimilarStock, int? MonthlyUnits, int? Starting,
    string? Reasoning = null, int? Confidence = null, string? Model = null)
{
    public string? DemandEvidence { get; init; }
    public string? FinancialAssessment { get; init; }
    public IReadOnlyList<string>? KeyRisks { get; init; }
    public IReadOnlyList<string>? NextSteps { get; init; }
    public int? CategoryUnitsSoldLast90Days { get; init; }
    public int? CategoryStockOnHand { get; init; }
    public int? StoreVisitorsPerDay { get; init; }
    public long? ProductId { get; init; }
    public long? LocationId { get; init; }
    public bool CategoryContextIsLocationScoped { get; init; }
    public int SupplierLeadTimeDays { get; init; }
    public int ForecastHorizonDays { get; init; }
    public int? SuggestedOrderQuantity { get; init; }
    public int? AvailableAtLocation { get; init; }
    public int? ReservedAtLocation { get; init; }
    public int? IncomingAtLocation { get; init; }
    public int? DemandDuringLeadTime { get; init; }
    public DemandForecastReport? Forecast { get; init; }
    public FirstPurchaseAssessment? FirstPurchase { get; init; }
    public PurchaseOutcomeLog? FollowThrough { get; init; }

    public static PurchaseScenario? Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty(nameof(Starting), out _)
                ? document.RootElement.Deserialize<PurchaseScenario>() : null;
        }
        catch (JsonException) { return null; }
    }
}

public sealed record SurplusForecast(int? RecentSales, int HorizonDays, int? Midpoint, int? Low, int? High, string Risk,
    string? Reasoning = null, int? Confidence = null, string? Model = null, string? PricingGuidance = null,
    bool SalesAreFromOrderHistory = false)
{
    public bool UsesSalesRunRate { get; init; }

    public static SurplusForecast? Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty(nameof(HorizonDays), out _)
                ? document.RootElement.Deserialize<SurplusForecast>() : null;
        }
        catch (JsonException) { return null; }
    }
}

public sealed record SurplusAnalysisContext(int? CategoryId, decimal? Price, string? Condition, int? AgeDays,
    bool SalesAreFromOrderHistory)
{
    public static SurplusAnalysisContext? Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object
                ? document.RootElement.Deserialize<SurplusAnalysisContext>() : null;
        }
        catch (JsonException) { return null; }
    }
}
