using Microsoft.EntityFrameworkCore;
using StockMind.Models;
using StockMind.Models.Database;
using System.Linq.Expressions;

namespace StockMind.Data;

internal static class PaymentInvoices
{
    private static readonly Expression<Func<Payment, bool>> IsInvoicePayment = payment =>
        payment.PaymentStatus == "paid" && payment.PaidAt != null && payment.Amount > 0
        && payment.PaymentMethod != "demo" && payment.PaymentMethod != "jopacc-cliq"
        && (payment.OrderId != null || payment.SubscriptionId != null);

    public static Func<Payment, bool> IsIssued { get; } = IsInvoicePayment.Compile();

    public static IQueryable<Payment> ForAccount(StockMindDb db, long userId) =>
        db.Payments.AsNoTracking().Where(IsInvoicePayment)
            .Where(payment => payment.OrderId != null
                ? payment.Order!.BuyerId == userId
                : payment.Subscription!.Seller.UserId == userId);

    // Called under the checkout or payment-confirmation transaction, before its final save.
    public static async Task QueueNotificationAsync(StockMindDb db, Payment payment, long? recipientId,
        CancellationToken cancellationToken = default)
    {
        if (recipientId is not long userId || payment.PaymentId <= 0 || !IsIssued(payment)) return;

        const string type = "invoice";
        var body = $"Invoice {InvoiceNumber.For(payment.PaymentId)} is ready.";
        if (db.Notifications.Local.Any(item => item.UserId == userId && item.NotificationType == type && item.Body == body)
            || await db.Notifications.AnyAsync(item => item.UserId == userId && item.NotificationType == type && item.Body == body,
                cancellationToken))
            return;

        db.Notifications.Add(new Notification
        {
            UserId = userId,
            NotificationType = type,
            Title = "Payment invoice ready",
            Body = body
        });
    }
}
