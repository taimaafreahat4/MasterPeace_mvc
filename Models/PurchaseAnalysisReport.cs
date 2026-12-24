using StockMind.Models.Database;
using StockMind.Data;
using StockMind.Services;

namespace StockMind.Models;

public sealed record PurchaseSellThrough(int Percent, int Sold, int Remaining, decimal NetCash);

public sealed class PurchaseAnalysisReport(AdvisorAnalysis analysis, PurchaseScenario? scenario)
{
    public AdvisorAnalysis Analysis { get; } = analysis;
    public PurchaseScenario? Scenario { get; } = scenario;
    public FirstPurchaseAssessment? FirstPurchase => Scenario?.FirstPurchase;
    public PurchaseFit? Fit => FirstPurchase?.Fit;
    public PurchaseDecisionDetails? Details => FirstPurchase?.Details;
    public PurchaseSnapshot? Snapshot => Details?.Snapshot;
    public bool NeedsRefresh => Snapshot is { EngineVersion: < PurchaseDecisionEngine.EngineVersion };
    public PurchaseOutcomeLog? FollowThrough => Scenario?.FollowThrough;
    public int? Quantity => Analysis.PurchaseQuantity;
    public decimal? Cost => Snapshot?.Totals.QuotedUnitCost ?? Analysis.PurchaseUnitCost;
    public decimal? Price => Snapshot?.Totals.QuotedSellingPrice ?? Analysis.ExpectedSellingPrice;
    public decimal? LandedUnitCost => Details?.Economics.LandedUnitCost ?? Cost;
    public decimal? ProceedsPerSale => Details?.Economics.ProceedsPerSale ?? Price;
    public decimal? Investment => Details?.Economics.UpfrontOrderCost ?? Quantity * LandedUnitCost;
    public decimal? Revenue => Snapshot?.Totals.Revenue ?? Quantity * Price;
    public decimal? ProfitPerUnit => Snapshot?.Totals.Economics.NetPerUnit ?? (ProceedsPerSale - LandedUnitCost);
    public decimal? FullProfit => Snapshot?.Totals.FullProfit ?? Quantity * ProfitPerUnit;
    public decimal? Margin => Snapshot?.Totals.Economics.MarginPercent ?? (Price is > 0 ? ProfitPerUnit / Price * 100 : null);
    public decimal? BreakEven => Snapshot is { } snapshot ? snapshot.Totals.BreakEven
        : ProceedsPerSale is > 0 && Investment is decimal amount ? Math.Ceiling(amount / ProceedsPerSale.Value) : null;
    public bool CanRecoverOrderCost => Quantity is > 0 && BreakEven is decimal needed && needed <= Quantity.Value;
    public DemandForecastReport? Forecast => Scenario?.Forecast;
    public bool UsesSimulatedSales => Forecast?.Sku?.StartsWith(RecommendationDemo.SkuPrefix, StringComparison.Ordinal) == true;
    public int? MonthlySales => Forecast?.HasSalesEvidence == true ? Forecast.SalesLast30Days : null;
    public int? FreeStock => Forecast is { } forecast ? Math.Max(0, forecast.Available - forecast.Reserved) : null;
    public long? StockAfterOrder => (long?)FreeStock + Quantity;
    public decimal? OrderMonths => MonthlySales is > 0 && Quantity is int quantity ? (decimal)quantity / MonthlySales.Value : null;
    public decimal? BreakEvenMonths => MonthlySales is > 0 ? BreakEven / MonthlySales.Value : null;
    public int? SavedSuggestion => FirstPurchase?.SuggestedUnits ?? Scenario?.SuggestedOrderQuantity ?? Scenario?.Starting;
    public int? SuggestedQuantity => ProfitPerUnit is <= 0 ? 0 : SavedSuggestion;
    public int? SmallerQuantity => Quantity is int planned && SuggestedQuantity is > 0 and <= 100000 && SuggestedQuantity < planned
        ? SuggestedQuantity : null;
    public decimal? SuggestedInvestment => Snapshot is { } snapshot ? snapshot.RecommendedCost : SuggestedQuantity * LandedUnitCost;
    public decimal? SuggestedMonths => MonthlySales is > 0 ? (decimal?)SuggestedQuantity / MonthlySales.Value : null;
    public string Decision => FirstPurchase?.Decision ?? (ProfitPerUnit is <= 0 ? "Review your pricing first"
        : SavedSuggestion == 0 ? "Postpone this order"
        : SmallerQuantity.HasValue ? "Try a smaller order"
        : SavedSuggestion.HasValue ? "Consider the planned order"
        : "Check demand before ordering");
    public string Tone => FirstPurchase?.Outcome switch
    {
        FirstPurchaseOutcome.AvoidOrder or FirstPurchaseOutcome.HoldTiming or FirstPurchaseOutcome.HoldCapital
            or FirstPurchaseOutcome.UseExistingStock or FirstPurchaseOutcome.AvoidRisk => "caution",
        FirstPurchaseOutcome.Proceed => "positive",
        not null => "review",
        _ => SuggestedQuantity == 0 ? "caution" : SmallerQuantity.HasValue || SuggestedQuantity is null ? "review" : "positive"
    };
    public string Evidence => FirstPurchase is null
        ? FirstText(Scenario?.DemandEvidence, Forecast?.EvidenceMessage)
            ?? "There is no product-level sales evidence in this saved analysis."
        : Details is { } details
            ? $"{details.DemandSource}. {(details.EvidenceOrders is int count ? $"{count:N0} delivered orders in the 90-day source window." : "Order count was not verified.")}"
            : "Customer commitments and manually entered comparable sales come from the quote form. The new product has no recorded sales in this store.";
    public string? Explanation => FirstPurchase is null ? FirstText(Scenario?.Reasoning, Analysis.Recommendation) : null;
    public string? FinancialAssessment => FirstPurchase is null ? Scenario?.FinancialAssessment : null;
    public IReadOnlyList<DemandForecastHistoryPoint> SalesHistory =>
        Forecast?.HasSalesEvidence == true ? Forecast.SalesHistory ?? [] : [];
    public IReadOnlyList<string> Risks => FirstPurchase is null
        ? Scenario?.KeyRisks?.Where(value => !string.IsNullOrWhiteSpace(value)).ToArray() ?? []
        : Fit?.Factors.Where(f => f.Level == PurchaseFitLevel.Unfavorable).Select(f => f.Detail).ToArray() ?? [];
    public IReadOnlyList<string> NextSteps => FirstPurchase is not null && Fit is null
        ? []
        : Scenario?.NextSteps?.Where(value => !string.IsNullOrWhiteSpace(value)).ToArray() ?? [];

    public int? CommittedToNewProduct => FirstPurchase?.ConfirmedCustomerUnits is int confirmed && Quantity is > 0
        ? Math.Min(Quantity.Value, Math.Max(0, confirmed))
        : null;

    public IReadOnlyList<PurchaseSellThrough> SellThrough => Snapshot?.Totals.SellThrough ??
        (Quantity is > 0 && Investment is decimal investment && ProceedsPerSale is decimal proceeds
            ? new[] { 25, 50, 75, 100 }.Select(percent =>
            {
                var sold = (int)Math.Ceiling(Quantity.Value * percent / 100m);
                return new PurchaseSellThrough(percent, sold, Quantity.Value - sold, sold * proceeds - investment);
            }).ToArray()
            : []);

    private static string? FirstText(params string?[] values) => values.FirstOrDefault(value =>
        !string.IsNullOrWhiteSpace(value) && !value.Trim().Equals("short action", StringComparison.OrdinalIgnoreCase)
        && !value.Trim().Equals("brief evidence-based explanation", StringComparison.OrdinalIgnoreCase))?.Trim();
}
