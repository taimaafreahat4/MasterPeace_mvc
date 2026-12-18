namespace StockMind.Models;

public sealed class DeliveryReceipt
{
    public long Id { get; set; }
    public long OrderId { get; set; }
    public long BuyerId { get; set; }
    public long? SellerId { get; set; }
    public string Status { get; set; } = "Pending";
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? SignedAtUtc { get; set; }
    public string? DocumentJson { get; set; }
    public string? DocumentHash { get; set; }
    public byte[]? SignatureImage { get; set; }
    public string? ServerSignature { get; set; }
    public string? SigningKeyId { get; set; }
    public string VerificationCode { get; set; } = "";
    public string? IpAddress { get; set; }
    public string? UserAgent { get; set; }
    public decimal? GeoLat { get; set; }
    public decimal? GeoLng { get; set; }
    public bool Flagged { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
public sealed class DeliveryOtp
{
    public long Id { get; set; }
    public long ReceiptId { get; set; }
    public long UserId { get; set; }
    public byte[] CodeHash { get; set; } = [];
    public byte[] Salt { get; set; } = [];
    public DateTime ExpiresAtUtc { get; set; }
    public int Attempts { get; set; }
    public int MaxAttempts { get; set; } = 3;
    public DateTime? ConsumedAtUtc { get; set; }
    public string Channel { get; set; } = "Email";
    public string MaskedTarget { get; set; } = "";
    public string Ip { get; set; } = "";
    public DateTime CreatedAtUtc { get; set; }
    public string? TokenHash { get; set; }
    public string? SessionHash { get; set; }
    public DateTime? TokenExpiresAtUtc { get; set; }
    public DateTime? TokenUsedAtUtc { get; set; }
}
public sealed class DeliveryAuditLog
{
    public long Id { get; set; }
    public long ReceiptId { get; set; }
    public string Action { get; set; } = "";
    public long ActorUserId { get; set; }
    public string ActorRole { get; set; } = "";
    public string Ip { get; set; } = "";
    public string UserAgent { get; set; } = "";
    public string DetailsJson { get; set; } = "{}";
    public DateTime CreatedAtUtc { get; set; }
}
public sealed class DeliveryIssue
{
    public long Id { get; set; }
    public long ReceiptId { get; set; }
    public long BuyerId { get; set; }
    public string Status { get; set; } = "Open";
    public DateTime CreatedAtUtc { get; set; }
}
public sealed class DeliveryTicketMessage
{
    public long Id { get; set; }
    public long IssueId { get; set; }
    public long ActorUserId { get; set; }
    public string ActorRole { get; set; } = "";
    public string Message { get; set; } = "";
    public long? VisibleToSellerId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}
public sealed class DeliveryEmail
{
    public long Id { get; set; }
    public long ReceiptId { get; set; }
    public long UserId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? SentAtUtc { get; set; }
    public DateTime? NextAttemptAtUtc { get; set; }
    public int Attempts { get; set; }
}
public sealed record DeliveryLine(long ItemId, long SellerId, string Product, int Quantity, int? UnitsPerLot, decimal UnitPrice, decimal Total);
public sealed record DeliveryDocument(int Version, long ReceiptId, long OrderId, string OrderNumber, long BuyerId,
    long[] SellerIds, DeliveryLine[] Items, string Nonce, DateTime SignedAtUtc, string Ip, string UserAgent, decimal? Latitude, decimal? Longitude, string Consent);
public sealed record DeliveryPage(DeliveryReceipt Receipt, string OrderNumber, IReadOnlyList<DeliveryLine> Lines, bool CanSign,
    bool CanDraw, string? MaskedEmail, IReadOnlyList<DeliveryAuditLog> Audits, IReadOnlyList<DeliveryIssue> Issues,
    IReadOnlyList<DeliveryTicketMessage> Messages);
