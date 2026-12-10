using StockMind.Data;
using StockMind.Models;

namespace StockMind.Services;

public sealed record ForecastHorizon(int Days, int? Low, int? Expected, int? High, string Coverage, string Tone);

public sealed class DemandForecastPlanning(DemandForecastReport report)
{
    public static IReadOnlyList<int> Periods { get; } = Array.AsReadOnly(new[] { 7, 30, 60, 90 });
    public int FreeStock => Math.Max(0, report.Available - report.Reserved);
    public long StockWithIncoming => (long)FreeStock + report.Incoming;
    public bool UsesSimulatedSales => report.IncludesTestDeliveries
        || report.Sku?.StartsWith(RecommendationDemo.SkuPrefix, StringComparison.Ordinal) == true;
    public int PeriodsWithSales => report.SalesHistory.Count(point => point.DeliveredUnits > 0);
    public ForecastHorizon Selected => Build(report.HorizonDays, report.ForecastLow, report.ForecastMidpoint, report.ForecastHigh);
    public IReadOnlyList<ForecastHorizon> Horizons => Periods.Select(days =>
    {
        if (days == report.HorizonDays) return Selected;
        var (low, expected, high) = DemandForecastService.CalculateRange(
            report.HasSalesEvidence ? report.SalesLast30Days : null, days);
        return Build(days, low, expected, high);
    }).ToArray();

    public string StockSummary
    {
        get
        {
            if (report.ForecastMidpoint is not int target || report.ForecastHigh is not int high)
                return "Demand coverage becomes available when this scope has recorded deliveries.";
            if (FreeStock >= high)
                return $"Current free stock covers the high scenario, with {FreeStock - high:N0} units left.";
            if (FreeStock >= target)
                return $"Current free stock covers expected demand. The high scenario needs {high - FreeStock:N0} more units.";
            if (StockWithIncoming >= target)
                return $"Current free stock is {target - FreeStock:N0} units below expected demand. Incoming stock could cover the gap once it arrives.";
            return $"Current free stock is {target - FreeStock:N0} units below expected demand. After incoming stock arrives, the gap would be {target - StockWithIncoming:N0} units.";
        }
    }

    private ForecastHorizon Build(int days, int? low, int? expected, int? high)
    {
        var (coverage, tone) = (expected, high) switch
        {
            (null, _) or (_, null) => ("Insufficient sales", "neutral"),
            (_, int upper) when FreeStock >= upper => ("Covers full range", "good"),
            (int midpoint, _) when FreeStock >= midpoint => ("Covers expected", "review"),
            _ => ("Below expected", "short")
        };
        return new ForecastHorizon(days, low, expected, high, coverage, tone);
    }
}
