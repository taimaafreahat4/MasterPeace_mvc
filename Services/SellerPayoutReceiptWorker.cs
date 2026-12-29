using Microsoft.EntityFrameworkCore;
using StockMind.Data;
using StockMind.Models.Database;

namespace StockMind.Services;

public sealed class SellerPayoutReceiptWorker(IServiceScopeFactory scopes, ILogger<SellerPayoutReceiptWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        try
        {
            do
            {
                try
                {
                    using var scope = scopes.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<StockMindDb>();
                    if (!await db.Database.SqlQueryRaw<int>("SELECT CASE WHEN COL_LENGTH(N'dbo.SellerPayouts', N'ReceiptEmailState') IS NULL THEN 0 ELSE 1 END AS Value").AnyAsync(v => v == 1, stoppingToken)) continue;
                    var ids = await db.SellerPayouts.AsNoTracking().Where(p => p.Environment == "Live" && p.Status == "SUCCESS"
                        && (p.ReceiptNotifiedAt == null || p.ReceiptEmailState == "Pending"))
                        .OrderBy(p => p.PaidAt).Select(p => p.Id).Take(20).ToListAsync(stoppingToken);
                    foreach (var id in ids) await Deliver(scope.ServiceProvider, id, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
                catch (Exception ex) { logger.LogWarning("Payout receipt processing deferred ({FailureType}).", ex.GetType().Name); }
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }

    private async Task Deliver(IServiceProvider services, Guid id, CancellationToken ct)
    {
        var db = services.GetRequiredService<StockMindDb>();
        SellerPayout payout;
        MonthlyFinancialStatement statement;
        bool email;
        await using (var tx = await Commerce.Lock(db))
        {
            payout = await db.SellerPayouts.SingleAsync(p => p.Id == id, ct);
            if (!SellerPayoutReceiptPdf.IsConfirmed(payout) || payout.Environment != "Live") return;
            statement = await db.MonthlyFinancialStatements.SingleAsync(s => s.StatementId == payout.StatementId, ct);
            if (payout.ReceiptNotifiedAt == null)
            {
                var userId = await db.SellerProfiles.Where(s => s.SellerId == payout.SellerId).Select(s => s.UserId).SingleAsync(ct);
                db.Notifications.Add(new Notification { UserId = userId, NotificationType = "seller-payout",
                    Title = "Payout received · تم استلام مستحقاتك",
                    Body = $"Payout {payout.Id:D}\nPayPal confirmed receipt of {payout.Amount:N2} {payout.Currency}. Your payout receipt is ready.",
                    CreatedAt = DateTime.UtcNow });
                payout.ReceiptNotifiedAt = DateTime.UtcNow;
            }
            email = payout.ReceiptEmailState == "Pending";
            if (email && await services.GetRequiredService<IPasswordResetEmailSender>().GetConfigurationIssueAsync(ct) is not null)
                email = false; // Retry when SMTP is configured; no email has been submitted.
            if (email) payout.ReceiptEmailState = "Sending";
            await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        }
        if (!email) return;
        try
        {
            var pdf = services.GetRequiredService<SellerPayoutReceiptPdf>().Create(payout, statement);
            var body = $"PayPal confirmed receipt of your StockMind seller payout.\nMonth: {statement.StatementMonth:MMMM yyyy}\nReceived: {payout.Amount:N2} {payout.Currency}\nSeller share: JOD {payout.JodAmount:N2}\nReference: {payout.BatchId}\nYour receipt is attached.\n\nتم تأكيد استلام مستحقاتك عبر PayPal. إيصال التحويل مرفق بهذه الرسالة، ومتاح أيضًا في My payouts.";
            await services.GetRequiredService<IPayoutReceiptEmailSender>().SendReceiptAsync(payout.RecipientEmail, body,
                SellerPayoutReceiptPdf.Filename(payout), pdf, ct);
            payout.ReceiptEmailState = "Sent"; payout.ReceiptEmailSentAt = DateTime.UtcNow;
        }
        catch (Exception ex)
        {
            // SMTP may have accepted an email before a timeout. Never resubmit automatically.
            payout.ReceiptEmailState = "Unknown";
            logger.LogWarning("Payout receipt {PayoutId} email requires delivery review ({FailureType}).", id, ex.GetType().Name);
        }
        await db.SaveChangesAsync(CancellationToken.None);
        db.ChangeTracker.Clear();
    }
}
