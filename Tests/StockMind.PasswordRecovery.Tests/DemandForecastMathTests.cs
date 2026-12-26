using StockMind.Services;
using StockMind.Models;
using Xunit;

namespace StockMind.PasswordRecovery.Tests;

public sealed class DemandForecastMathTests
{
    private static readonly DateOnly Today = new(2026, 12, 25);
    private static readonly DemandForecastOptions Options = new();

    [Fact]
    public void FlatSalesProduceNinetyUnitsForThirtyDays()
    {
        var data = Enumerable.Range(0, 90).Select(i =>
            new ForecastDailyObservation(Today.AddDays(i - 90), 3, true)).ToArray();
        var result = DemandForecastMath.Calculate(data, Today, Options)!;
        Assert.Equal(90, result.Periods.Single(x => x.Days == 30).Expected);
        Assert.Equal("High", result.Confidence);
        Assert.True(result.Periods.Single(x => x.Days == 30).Low <= 90);
        Assert.True(result.Periods.Single(x => x.Days == 30).High >= 90);
    }

    [Fact]
    public void OutOfStockDaysAreExcludedFromDailyRate()
    {
        var data = Enumerable.Range(0, 30).Select(i =>
            new ForecastDailyObservation(Today.AddDays(i - 30), i < 6 ? 0 : 4, i >= 6)).ToArray();
        var result = DemandForecastMath.Calculate(data, Today, Options)!;
        Assert.InRange(result.DailyRate, 3.99, 4.01);
        Assert.Equal(120, result.Periods.Single(x => x.Days == 30).Expected);
    }

    [Fact]
    public void SparseHistoryHasNoFalsePrecision()
    {
        var data = Enumerable.Range(0, 20).Select(i =>
            new ForecastDailyObservation(Today.AddDays(i - 20), 3)).ToArray();
        Assert.Null(DemandForecastMath.Calculate(data, Today, Options));
    }

    [Fact]
    public void SingleSpikeDoesNotDominateThirtyDayForecast()
    {
        var data = Enumerable.Range(0, 90).Select(i =>
            new ForecastDailyObservation(Today.AddDays(i - 90), i == 88 ? 100 : 3, true)).ToArray();
        var result = DemandForecastMath.Calculate(data, Today, Options)!;
        Assert.InRange(result.Periods.Single(x => x.Days == 30).Expected, 85, 105);
    }

    [Fact]
    public void LongerHorizonKeepsOrderedIntegerIntervals()
    {
        var data = Enumerable.Range(0, 90).Select(i =>
            new ForecastDailyObservation(Today.AddDays(i - 90), i % 7 == 0 ? 2 : 3, true)).ToArray();
        var result = DemandForecastMath.Calculate(data, Today, Options)!;
        foreach (var period in result.Periods)
        {
            Assert.True(period.Low >= 0 && period.Low <= period.Expected && period.Expected <= period.High);
        }
        Assert.True(result.Periods.Single(x => x.Days == 90).High - result.Periods.Single(x => x.Days == 90).Low
            > result.Periods.Single(x => x.Days == 7).High - result.Periods.Single(x => x.Days == 7).Low);
    }

    [Fact]
    public void PdfUsesTheSameSelectedForecastNumbers()
    {
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Evaluation;
        var data = Enumerable.Range(0, 90).Select(i =>
            new ForecastDailyObservation(Today.AddDays(i - 90), 3, true)).ToArray();
        var statistics = DemandForecastMath.Calculate(data, Today, Options)!;
        var selected = statistics.Periods.Single(x => x.Days == 30);
        var report = new DemandForecastReport(1, "Test product", null, "Clothing", 30, null,
            "All locations", Today.AddDays(-90).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            Today.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), 50, 0, 0, 90,
            selected.Low, selected.Expected, selected.High, true, "Delivered orders", "Jordan local day",
            Array.Empty<DemandForecastStockRow>(), Array.Empty<DemandForecastHistoryPoint>())
        { Statistics = statistics };
        var pdf = new DemandForecastPdfService().Create(report, "Test store", null, "", "");
        Assert.True(pdf.Length > 1000);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
    }

    [Fact]
    public void OptionalTrendSwitchChangesTheForecastWhenTrendIsSupported()
    {
        var data = Enumerable.Range(0, 90).Select(i =>
            new ForecastDailyObservation(Today.AddDays(i - 90), i < 60 ? 2 : 6, true)).ToArray();
        var without = DemandForecastMath.Calculate(data, Today, Options,
            new ForecastFactorSelection(false, false, false))!;
        var with = DemandForecastMath.Calculate(data, Today, Options,
            new ForecastFactorSelection(true, false, false))!;
        Assert.True(with.Periods.Single(x => x.Days == 30).Expected
            > without.Periods.Single(x => x.Days == 30).Expected);
        Assert.Equal("custom", with.Model);
        Assert.True(with.Drivers.Single(x => x.Name == "Trend").Applied);
        Assert.False(without.Drivers.Single(x => x.Name == "Trend").Applied);
    }
}
