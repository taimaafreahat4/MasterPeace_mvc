using System;
using System.Collections.Generic;

namespace StockMind.Models.Database;

public partial class Notification
{
    public long NotificationId { get; set; }

    public long UserId { get; set; }

    public string Title { get; set; } = null!;

    public string Body { get; set; } = null!;

    public string? NotificationType { get; set; }

    public bool IsRead { get; set; }

    public DateTime CreatedAt { get; set; }

    public virtual User User { get; set; } = null!;

    public long? GetInvoicePaymentId()
    {
        const string prefix = "Invoice ";
        const string suffix = " is ready.";
        if (NotificationType != "invoice" || !Body.StartsWith(prefix, StringComparison.Ordinal)
            || !Body.EndsWith(suffix, StringComparison.Ordinal) || Body.Length <= prefix.Length + suffix.Length)
            return null;
        return StockMind.Models.InvoiceNumber.TryParse(Body[prefix.Length..^suffix.Length], out var paymentId)
            ? paymentId : null;
    }

    public string? GetTrackedOrderNumber()
    {
        const string prefix = "Order ";
        if (!Body.StartsWith(prefix, StringComparison.Ordinal)) return null;

        var end = NotificationType switch
        {
            "shipping" => Body.IndexOf(':', prefix.Length),
            "order" => Body.IndexOf(" is being processed.", prefix.Length, StringComparison.Ordinal),
            _ => -1
        };
        return end > prefix.Length ? Body[prefix.Length..end] : null;
    }

    public string? GetSellerSaleOrderNumber()
    {
        const string deliveryPrefix="Order ";
        const string deliverySuffix=" · Delivery verified";
        if(NotificationType=="seller-delivery" && Body.StartsWith(deliveryPrefix,StringComparison.Ordinal)
            && Body.EndsWith(deliverySuffix,StringComparison.Ordinal))
            return Body[deliveryPrefix.Length..^deliverySuffix.Length];
        if (NotificationType != "seller-sale") return null;
        const string header = "Order ";
        if (Body.StartsWith(header, StringComparison.Ordinal) && Body.IndexOf('\n') is int end && end > header.Length)
            return Body[header.Length..end];
        const string legacy = " · Order: ";
        var index = Body.LastIndexOf(legacy, StringComparison.Ordinal);
        return index < 0 ? null : Body[(index + legacy.Length)..].Trim();
    }
}
