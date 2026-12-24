namespace StockMind.Models.Database;

public sealed class MarketplaceCommissionEntry
{
    public long CommissionEntryId { get; set; }
    public long SellerId { get; set; }
    public long? StatementId { get; set; }
    public long? OrderId { get; set; }
    public long? OrderItemId { get; set; }
    public long? ProductId { get; set; }
    public long? SourcePaymentId { get; set; }
    public long? RelatedEntryId { get; set; }
    public string EntryType { get; set; } = "Sale";
    public string IdempotencyKey { get; set; } = "";
    public string StoreNameSnapshot { get; set; } = "";
    public string? ProductNameSnapshot { get; set; }
    public string Currency { get; set; } = "JOD";
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal GrossProductSales { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal RefundAmount { get; set; }
    public decimal NetProductSales { get; set; }
    public decimal CommissionRate { get; set; } = 0.30m;
    public decimal CommissionAmount { get; set; }
    public decimal SellerEarnings { get; set; }
    public string PaymentStatusSnapshot { get; set; } = "paid";
    public DateTime TransactionAt { get; set; }
    public DateTime EligibilityAt { get; set; }
    public DateTime SettlementMonth { get; set; }
    public DateTime CreatedAt { get; set; }
    public long? CreatedByUserId { get; set; }
}

public sealed class MonthlyFinancialStatement
{
    public long StatementId { get; set; }
    public long SellerId { get; set; }
    public DateTime StatementMonth { get; set; }
    public string StoreNameSnapshot { get; set; } = "";
    public string Currency { get; set; } = "JOD";
    public int EligibleOrderCount { get; set; }
    public int QuantitySold { get; set; }
    public decimal GrossProductSales { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal RefundAmount { get; set; }
    public decimal NetProductSales { get; set; }
    public decimal CommissionRate { get; set; } = 0.30m;
    public decimal CommissionAmount { get; set; }
    public decimal SellerEarnings { get; set; }
    public decimal SettledAmount { get; set; }
    public decimal OutstandingAmount { get; set; }
    public string StatementStatus { get; set; } = "Pending";
    public DateTime GeneratedAt { get; set; }
    public DateTime? FinalizedAt { get; set; }
    public DateTime? LastSettlementAt { get; set; }
}

public sealed class SettlementReceipt
{
    public long SettlementReceiptId { get; set; }
    public long StatementId { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "JOD";
    public string PaymentMethod { get; set; } = "manual";
    public string? ExternalReference { get; set; }
    public string ReceiptStatus { get; set; } = "Pending";
    public string? Notes { get; set; }
    public long RecordedByUserId { get; set; }
    public DateTime RecordedAt { get; set; }
    public long? ConfirmedByUserId { get; set; }
    public DateTime? ConfirmedAt { get; set; }
}

public sealed class CommissionPaymentBatch
{
    public Guid CommissionPaymentBatchId { get; set; }
    public long SellerId { get; set; }
    public decimal JodAmount { get; set; }
    public decimal PayPalAmount { get; set; }
    public string PayPalCurrency { get; set; } = "USD";
    public string PaymentStatus { get; set; } = "Creating";
    public string? PayPalOrderId { get; set; }
    public string? PayPalCaptureId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? CapturedAtUtc { get; set; }
}

public sealed class SellerConversation
{
    public long ConversationId { get; set; }
    public long SellerId { get; set; }
    public long? AssignedAdminUserId { get; set; }
    public string Subject { get; set; } = "";
    public string Category { get; set; } = "General Inquiry";
    public string ConversationStatus { get; set; } = "Open";
    public long? RelatedStatementId { get; set; }
    public long? RelatedOrderId { get; set; }
    public long? RelatedProductId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public DateTime? ArchivedAt { get; set; }
}

public sealed class SellerConversationMessage
{
    public long MessageId { get; set; }
    public long ConversationId { get; set; }
    public long SenderUserId { get; set; }
    public string SenderRole { get; set; } = "seller";
    public string MessageContent { get; set; } = "";
    public DateTime SentAt { get; set; }
    public DateTime? ReadByAdminAt { get; set; }
    public DateTime? ReadBySellerAt { get; set; }
}
