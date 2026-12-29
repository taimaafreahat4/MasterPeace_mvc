using Microsoft.EntityFrameworkCore;
using StockMind.Data;
using StockMind.Models.Database;

namespace StockMind.Services;

public sealed class SellerPayoutService(StockMindDb db, BusinessCalendar calendar, IWebHostEnvironment host, PayPalPaymentService paypal)
{
    // A fixed presentation date keeps draft IDs stable across restarts.
    public DateTime? DemoDay => host.IsDevelopment() && paypal.Environment == "Sandbox"
        ? new DateTime(2026, 12, 26) : null;

    private static readonly Dictionary<long, decimal> DemoSales = new()
    {
        [3] = 20m, [4] = 35m, [5] = 50m, [20003] = 18m, [30005] = 12m
    };

    public bool IsSample(long sellerId, DateTime? day) =>
        day.HasValue && day.Value.Date == DemoDay && DemoSales.ContainsKey(sellerId);

    public const string SampleRecipient = "recipient@stockmind.example.invalid";

    public async Task<(MonthlyFinancialStatement Statement, string? Reason)> Daily(MonthlyFinancialStatement source, DateTime day, CancellationToken ct)
    {
        day = day.Date;
        var start = calendar.ToUtc(day); var end = calendar.ToUtc(day.AddDays(1));
        var rows = db.MarketplaceCommissionEntries.AsNoTracking().Where(e => e.SellerId == source.SellerId
            && e.SettlementMonth == source.StatementMonth && e.EligibilityAt >= start && e.EligibilityAt < end);
        var s = new MonthlyFinancialStatement { StatementId = source.StatementId, SellerId = source.SellerId,
            StoreNameSnapshot = source.StoreNameSnapshot, StatementMonth = source.StatementMonth,
            NetProductSales = await rows.SumAsync(e => (decimal?)e.NetProductSales, ct) ?? 0,
            CommissionAmount = await rows.SumAsync(e => (decimal?)e.CommissionAmount, ct) ?? 0,
            SellerEarnings = await rows.SumAsync(e => (decimal?)e.SellerEarnings, ct) ?? 0 };
        if (IsSample(source.SellerId, day))
        {
            if (await rows.AnyAsync(ct)) return (s, "Recorded sales overlap this demo date. Test payout blocked.");
            s.NetProductSales = DemoSales[source.SellerId];
            s.CommissionAmount = decimal.Round(s.NetProductSales * .30m, 2);
            s.SellerEarnings = s.NetProductSales - s.CommissionAmount;
            var approved = await db.SellerProfiles.AnyAsync(x => x.SellerId == source.SellerId
                && x.VerificationStatus == "approved" && x.User.AccountStatus == "active", ct);
            return (s, approved ? null : "This store is no longer active and approved.");
        }
        string? reason = null;
        if (day > calendar.ToLocal(DateTime.UtcNow).Date) reason = "Choose today or an earlier day.";
        else if (s.SellerEarnings <= 0) reason = "No eligible earnings for this day.";
        else if (await rows.AnyAsync(e => e.Currency != "JOD" || e.NetProductSales > 0 && (e.SourcePaymentId == null
            || !db.Payments.Any(p => p.PaymentId == e.SourcePaymentId && p.OrderId == e.OrderId && p.SubscriptionId == null
                && p.PaymentStatus == "paid" && p.PaymentMethod == "paypal" && p.ProviderReference != null && p.ProviderReference != "")), ct))
            reason = "This day includes unverified or non-PayPal receipts.";
        reason ??= await RecipientBlockReason(source.SellerId, ct, daily: true);
        return (s, reason);
    }
    public async Task<string?> BlockReason(MonthlyFinancialStatement s, CancellationToken ct)
    {
        if (s.StatementMonth >= calendar.MonthStart(DateTime.UtcNow)) return "Available after the month closes.";
        if (s.FinalizedAt is null) return "This closed month is awaiting statement finalization.";
        if (s.Currency != "JOD" || s.SellerEarnings <= 0 || s.CommissionRate != .30m) return "No eligible 70% balance to transfer.";
        if (s.SettledAmount != 0 || await db.SettlementReceipts.AnyAsync(r => r.StatementId == s.StatementId && r.ReceiptStatus == "Confirmed", ct))
            return "Historical commission payment: reconcile this statement before payout.";
        var entries = db.MarketplaceCommissionEntries.Where(e => e.SellerId == s.SellerId && e.SettlementMonth == s.StatementMonth);
        if (await entries.AnyAsync(e => e.Currency != "JOD" && e.NetProductSales != 0, ct))
            return "Mixed-currency statement requires accounting reconciliation.";
        if (await entries.SumAsync(e => (decimal?)e.SellerEarnings, ct) != s.SellerEarnings
            || await entries.SumAsync(e => (decimal?)e.NetProductSales, ct) != s.NetProductSales
            || await entries.SumAsync(e => (decimal?)e.CommissionAmount, ct) != s.CommissionAmount
            || s.NetProductSales - s.CommissionAmount != s.SellerEarnings)
            return "Statement totals changed. Financial review required.";
        if (await entries.AnyAsync(e => e.NetProductSales > 0 && (e.SourcePaymentId == null
            || !db.Payments.Any(p => p.PaymentId == e.SourcePaymentId && p.OrderId == e.OrderId
                && p.SubscriptionId == null && p.PaymentMethod == "paypal" && p.PaymentStatus == "paid"
                && p.ProviderReference != null && p.ProviderReference != "")), ct))
            return "Includes cash, manual or unverified receipts. Reconcile funds received by the platform first.";
        if (await db.MonthlyFinancialStatements.AnyAsync(x => x.SellerId == s.SellerId && x.SellerEarnings < 0, ct))
            return "Refund or negative balance requires reconciliation before payout.";
        return await RecipientBlockReason(s.SellerId, ct);
    }

    private async Task<string?> RecipientBlockReason(long sellerId, CancellationToken ct, bool daily = false)
    {
        var seller = await db.SellerProfiles.AsNoTracking().Where(s => s.SellerId == sellerId)
            .Select(s => new { s.VerificationStatus, s.User.AccountStatus, s.User.EmailVerified, s.User.Email }).SingleOrDefaultAsync(ct);
        if (seller is null || seller.VerificationStatus != "approved" || seller.AccountStatus != "active")
            return "The seller account must be active and approved.";
        if (!seller.EmailVerified || !System.Net.Mail.MailAddress.TryCreate(seller.Email, out _))
            return "The seller must verify a valid recipient email.";
        if (seller.Email.Trim().EndsWith(".invalid", StringComparison.OrdinalIgnoreCase)
            && !(daily && seller.Email.Trim().EndsWith("@stockmind.example.invalid", StringComparison.OrdinalIgnoreCase)))
            return "Demo email: a valid PayPal recipient is required.";
        return null;
    }
}
