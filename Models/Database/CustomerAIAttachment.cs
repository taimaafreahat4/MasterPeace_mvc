namespace StockMind.Models.Database;

public sealed class CustomerAIAttachment
{
    public long AttachmentId { get; set; }
    public long MessageId { get; set; }
    public string StorageKey { get; set; } = null!;
    public string MimeType { get; set; } = null!;
    public long FileSize { get; set; }
    public DateTime CreatedAt { get; set; }
    public CustomerAIMessage Message { get; set; } = null!;
}
