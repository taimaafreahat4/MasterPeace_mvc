namespace StockMind.Models;

public static class InvoiceNumber
{
    private const string Prefix = "INV-";

    public static string For(long paymentId) =>
        Prefix + paymentId.ToString("D8", System.Globalization.CultureInfo.InvariantCulture);

    public static bool TryParse(string? value, out long paymentId)
    {
        paymentId = 0;
        return value?.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) == true
            && long.TryParse(value.AsSpan(Prefix.Length), System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out paymentId)
            && paymentId > 0;
    }
}

public sealed record InvoiceSummary(long PaymentId, DateTime PaidAt, decimal Amount, string Currency,
    string Method, string? OrderNumber, string? PlanName)
{
    public string Number => InvoiceNumber.For(PaymentId);
}

public sealed record InvoiceList(IReadOnlyList<InvoiceSummary> Items, string Query, int Page, int PageCount, int Total);

public sealed record InvoiceLine(string Name, string? Store, int Quantity, int? UnitsPerLot,
    decimal UnitPrice, decimal Total);

public sealed record InvoiceDetail(InvoiceSummary Summary, string BillTo, string? Address, long? OrderId,
    decimal Subtotal, decimal Shipping, decimal ServiceFee, decimal Total, IReadOnlyList<InvoiceLine> Lines);
