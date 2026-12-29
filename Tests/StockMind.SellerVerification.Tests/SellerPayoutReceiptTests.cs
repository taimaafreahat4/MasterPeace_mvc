using System.Text;
using QuestPDF.Infrastructure;
using StockMind.Models.Database;
using StockMind.Services;
using Xunit;

namespace StockMind.PasswordRecovery.Tests;

public sealed class SellerPayoutReceiptTests
{
    [Theory]
    [InlineData("SUCCESS", true)]
    [InlineData("PENDING", false)]
    [InlineData("UNCLAIMED", false)]
    [InlineData("FAILED", false)]
    [InlineData("RETURNED", false)]
    public void ReceiptRequiresConfirmedSuccessfulItem(string status, bool expected)
    {
        Assert.Equal(expected, SellerPayoutReceiptPdf.IsConfirmed(Payout(status)));
    }

    [Fact]
    public void MissingProviderItemDoesNotIssueReceipt()
    {
        var p = Payout("SUCCESS"); p.ItemId = null;
        Assert.False(SellerPayoutReceiptPdf.IsConfirmed(p));
    }

    [Fact]
    public void ProducesPdfAndRefusesDifferentSellerStatement()
    {
        QuestPDF.Settings.License = LicenseType.Community;
        var p = Payout("SUCCESS");
        var s = new MonthlyFinancialStatement { StatementId = 3, SellerId = 5, StoreNameSnapshot = "Test store",
            StatementMonth = new DateTime(2026, 11, 1), NetProductSales = 100, CommissionAmount = 30, SellerEarnings = 70 };
        var bytes = new SellerPayoutReceiptPdf().Create(p, s);
        Assert.Equal("%PDF", Encoding.ASCII.GetString(bytes, 0, 4));
        Assert.True(bytes.Length > 1000);
        s.SellerId = 99;
        Assert.Throws<InvalidOperationException>(() => new SellerPayoutReceiptPdf().Create(p, s));
    }

    [Fact]
    public void NotificationLinksOnlyToItsValidPayoutId()
    {
        var id = Guid.NewGuid();
        var n = new Notification { NotificationType = "seller-payout", Body = $"Payout {id:D}\nReceipt ready" };
        Assert.Equal(id, n.GetPayoutId());
        n.NotificationType = "invoice"; Assert.Null(n.GetPayoutId());
        n.NotificationType = "seller-payout"; n.Body = "Payout invalid\nReceipt ready"; Assert.Null(n.GetPayoutId());
    }

    private static SellerPayout Payout(string status) => new() { Id = Guid.NewGuid(), StatementId = 3, SellerId = 5,
        Status = status, PaidAt = DateTime.UtcNow, RecipientEmail = "seller@example.invalid", JodAmount = 70,
        Amount = 98, Currency = "USD", Environment = "Live", BatchId = "batch-1", ItemId = "item-1" };
}
