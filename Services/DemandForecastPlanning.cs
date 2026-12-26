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
        var calculated = report.Statistics?.Periods.FirstOrDefault(period => period.Days == days);
        var (low, expected, high) = calculated is not null
            ? ((int?)calculated.Low, (int?)calculated.Expected, (int?)calculated.High)
            : ((int?)null, (int?)null, (int?)null);
        return Build(days, low, expected, high);
    }).ToArray();

    public string StockSummary
    {
        get
        {
            if (report.ForecastMidpoint is not int target)
                return "Demand coverage becomes available when this scope has recorded deliveries.";
            if (FreeStock >= target)
                return $"Current free stock covers estimated demand, with {FreeStock - target:N0} units left.";
            if (StockWithIncoming >= target)
                return $"Current free stock is {target - FreeStock:N0} units below expected demand. Incoming stock could cover the gap once it arrives.";
            return $"Current free stock is {target - FreeStock:N0} units below expected demand. After incoming stock arrives, the gap would be {target - StockWithIncoming:N0} units.";
        }
    }

    private ForecastHorizon Build(int days, int? low, int? expected, int? high)
    {
        var (coverage, tone) = expected switch
        {
            null => ("Insufficient sales", "neutral"),
            int units when FreeStock >= units => ("Covers estimate", "good"),
            _ => ("Below expected", "short")
        };
        return new ForecastHorizon(days, low, expected, high, coverage, tone);
    }
}
