namespace StockMind.Models.Database;

public sealed class SellerPayout
{
    public Guid Id { get; set; }
    public long StatementId { get; set; }
    public long SellerId { get; set; }
    public string RecipientEmail { get; set; } = "";
    public decimal JodAmount { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "USD";
    public string Environment { get; set; } = "Sandbox";
    public string Status { get; set; } = "Draft";
    public string? BatchId { get; set; }
    public string? ItemId { get; set; }
    public long PreparedBy { get; set; }
    public long? SentBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? SentAt { get; set; }
    public DateTime? CheckedAt { get; set; }
    public DateTime? PaidAt { get; set; }
    public DateTime? TestDay { get; set; }
    public decimal? SalesSnapshot { get; set; }
    public decimal? CommissionSnapshot { get; set; }
    public DateTime? ReceiptNotifiedAt { get; set; }
    public string ReceiptEmailState { get; set; } = "Pending";
    public DateTime? ReceiptEmailSentAt { get; set; }
}
