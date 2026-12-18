using StockMind.Services;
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
}
