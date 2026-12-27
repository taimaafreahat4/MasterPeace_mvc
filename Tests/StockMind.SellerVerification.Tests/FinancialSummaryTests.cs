using StockMind.Models;
using Xunit;

namespace StockMind.PasswordRecovery.Tests;

public sealed class FinancialSummaryTests
{
    [Fact]
    public void RevenueCountsActualPaymentsSeparatelyFromOutstandingCommissionAndForeignCurrency()
    {
        var rows = new[] {
            Payment("subscription", 20, "JOD"), Payment("commission", 30, "JOD"),
            Payment("commission", 10, "JOD"), Payment("subscription", 99, "USD")
        };
        var report = new FinancialReportPage("2026-12", "December 2026", "all", rows,
            new[] { new MonthlyCommissionRow(1, 1, "Store", new DateTime(2026,12,1), 10, 500, 150, 40, 110, true) }, 110);
        Assert.Equal(20, report.SubscriptionIncome);
        Assert.Equal(40, report.CommissionIncome);
        Assert.Equal(60, report.TotalReceived);
        Assert.NotEqual(report.TotalReceived, report.Statements.Sum(s => s.Commission) + report.SubscriptionIncome);
    }

    [Theory]
    [InlineData("all", 2)]
    [InlineData("subscription", 1)]
    [InlineData("commission", 1)]
    public void PaymentTabsFilterRowsWithoutChangingPeriodTotals(string tab, int count)
    {
        var report = new FinancialReportPage("2026-12", "December 2026", tab,
            new[] { Payment("subscription", 20, "JOD"), Payment("commission", 30, "JOD") },
            Array.Empty<MonthlyCommissionRow>(), 0);
        Assert.Equal(count, report.VisiblePayments.Count());
        Assert.Equal(50, report.TotalReceived);
    }

    [Fact]
    public void EmptyReportHasZeroRevenue()
    {
        var report = new FinancialReportPage("all", "All time", "all",
            Array.Empty<PlatformPaymentRow>(), Array.Empty<MonthlyCommissionRow>(), 0);
        Assert.Equal(0, report.TotalReceived);
        Assert.Empty(report.VisiblePayments);
    }

    private static PlatformPaymentRow Payment(string type, decimal amount, string currency) =>
        new(new DateTime(2026,12,15), type, 1, "Store", "Payment", "reference", amount, currency, "/FinancialReports");
}
