using System.Globalization;
using System.Text.RegularExpressions;
using StockMind.Models;
using StockMind.Services;
using Xunit;

namespace StockMind.PasswordRecovery.Tests;

public sealed class ForecastPresentationTests
{
    [Fact]
    public void ConstantDailySalesProduceTwelveIndependentCalendarMonthTotals()
    {
        var today = new DateOnly(2026, 12, 27);
        var history = Enumerable.Range(1, 365).Select(n => new ForecastDailyObservation(today.AddDays(-n), 3, true)).ToArray();
        var result = DemandForecastMath.Calculate(history, today, new DemandForecastOptions())!;
        Assert.Equal(12, result.Next12Months.Count);
        for (var i = 0; i < 12; i++)
        {
            var month = result.Next12Months[i];
            Assert.Equal(new DateOnly(2027, 1, 1).AddMonths(i), month.MonthStart);
            Assert.Equal(3 * DateTime.DaysInMonth(month.MonthStart.Year, month.MonthStart.Month), month.Expected);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ChartShowsExactlyTheCalculatedWholeUnitsAndAllTwelveMonths(bool arabic)
    {
        var today = new DateOnly(2026, 12, 27);
        var result = DemandForecastMath.Calculate(Enumerable.Range(1, 90)
            .Select(n => new ForecastDailyObservation(today.AddDays(-n), 2, true)).ToArray(), today, new())!;
        var report = new DemandForecastReport(1, "Test", null, "Clothing", 30, null, "All locations", DateTime.UtcNow.AddDays(-90),
            DateTime.UtcNow, 180, 0, 0, 60, 40, 60, 80, true, "", "", [], []) { Statistics = result };
        var svg = DemandForecastChartBuilder.ForecastTimeline(report, arabic);
        var points = Regex.Matches(svg, "data-month=\"([^\"]+)\" data-units=\"(\\d+)\"");
        Assert.Equal(12, points.Count);
        for (var i = 0; i < 12; i++)
        {
            Assert.Equal(result.Next12Months[i].MonthStart.ToString("yyyy-MM", CultureInfo.InvariantCulture), points[i].Groups[1].Value);
            Assert.Equal(result.Next12Months[i].Expected.ToString(CultureInfo.InvariantCulture), points[i].Groups[2].Value);
        }
        var changedStock = report with { Available = 999999, Reserved = 1000, Incoming = 5000 };
        Assert.Equal(svg, DemandForecastChartBuilder.ForecastTimeline(changedStock, arabic));
        Assert.DoesNotContain("NaN", svg);
    }

    [Fact]
    public void MissingHistoryDoesNotInventTwelveForecastPoints()
    {
        var report = new DemandForecastReport(1, "Test", null, "Clothing", 30, null, "All locations", DateTime.UtcNow, DateTime.UtcNow,
            20, 0, 0, 0, null, null, null, false, "", "", [], []);
        Assert.Equal("", DemandForecastChartBuilder.ForecastTimeline(report));
    }
}
