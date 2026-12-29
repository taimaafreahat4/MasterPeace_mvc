using StockMind.Models.Database;
namespace StockMind.Models;

public sealed record SellerPayoutRow(MonthlyFinancialStatement Statement, SellerPayout? Payout, string? BlockReason)
{
    public bool Confirmed => Payout is not null && StockMind.Services.SellerPayoutReceiptPdf.IsConfirmed(Payout);
    public bool Reviewable => BlockReason is null && (Payout is null || Payout.Status == "Draft" && Payout.JodAmount == Statement.SellerEarnings);
    public string State => Confirmed ? "paid" : Payout?.Status switch
    {
        "Submitting" or "Processing" or "PENDING" or "UNCLAIMED" or "SUCCESS" => "processing",
        "Unknown" or "FAILED" or "DENIED" or "RETURNED" or "REFUNDED" or "BLOCKED" or "CANCELED" => "attention",
        "Draft" when Payout.JodAmount != Statement.SellerEarnings => "attention",
        null or "Draft" => Reviewable ? "ready" : "blocked",
        _ => "attention"
    };
    public string StateLabel => State switch { "paid" => "Paid", "ready" => "Ready for review", "processing" => "In progress", "attention" => "Needs attention", _ => "Not ready" };
}
public sealed record SellerPayoutPage(IReadOnlyList<SellerPayoutRow> Rows, bool Admin, bool Enabled, string Environment,
    DateTime? TestDay = null, string? Month = null, string? Status = null, string? Query = null,
    IReadOnlyList<DateTime>? Months = null, DateTime? Today = null);
public sealed record SellerPayoutConfirmation(SellerPayout Payout, MonthlyFinancialStatement Statement, bool Enabled);
