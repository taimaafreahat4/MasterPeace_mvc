using StockMind.Services;
using StockMind.Models;
using System.Xml.Linq;
using Xunit;

namespace StockMind.PasswordRecovery.Tests;

public sealed class DemandForecastTests
{
    [Theory]
    [InlineData(108, 30, 86, 108, 130)]
    [InlineData(108, 60, 172, 216, 260)]
    [InlineData(30, 7, 5, 7, 9)]
    public void RangeUsesDeliveredUnitsAndSelectedPeriod(long sales, int days, int low, int expected, int high)
    {
        var result = DemandForecastService.CalculateRange(sales, days);
        Assert.Equal((low, expected, high), (result.Low!.Value, result.Midpoint!.Value, result.High!.Value));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0L)]
    public void MissingOrZeroSalesDoNotCreateAnEstimate(long? sales)
    {
        Assert.Equal(((int?)null, (int?)null, (int?)null), DemandForecastService.CalculateRange(sales, 30));
    }

    [Theory]
    [InlineData(10, 0, 21, false)]
    [InlineData(15, 5, 21, true)]
    [InlineData(0, 0, 21, false)]
    [InlineData(21, 0, 21, false)]
    [InlineData(1000, 0, 21, false)]
    public void ChartComparesDemandWithUnreservedStock(int available, int reserved, int expected, bool arabic)
    {
        var now = new DateTime(2026, 12, 21, 0, 0, 0, DateTimeKind.Utc);
        var report = new DemandForecastReport(1, "Product", null, "Clothing", 30, null, "All locations",
            now.AddDays(-30), now, available, reserved, 0, 21, 16, expected, 26, true,
            "", "", Array.Empty<DemandForecastStockRow>(), Array.Empty<DemandForecastHistoryPoint>());
        var document = XDocument.Parse(DemandForecastChartBuilder.Timeline(report, arabic));
        var labels = string.Join(" ", document.Descendants().Where(x => x.Name.LocalName == "text").Select(x => x.Value));
        var free = Math.Max(0, available - reserved);
        Assert.Contains(arabic ? $"{free} قطعة" : $"{free} units", labels);
        Assert.Contains(arabic ? $"≈ {expected} قطعة" : $"≈ {expected} units", labels);
        Assert.DoesNotContain("NaN", document.ToString());
        if (free < expected)
            Assert.Contains(arabic ? "قطعة إضافية" : "more units", labels);

        var noEvidence = XDocument.Parse(DemandForecastChartBuilder.Timeline(report with
        { HasSalesEvidence = false, ForecastMidpoint = null, ForecastLow = null, ForecastHigh = null }, arabic));
        Assert.DoesNotContain("≈", noEvidence.Root!.Value);
        Assert.Contains(arabic ? "كافية" : "Not enough", noEvidence.Root!.Value);
    }
}
