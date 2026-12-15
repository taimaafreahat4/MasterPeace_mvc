namespace StockMind.Models.Database;

public sealed class CustomerAIFeedback
{
    public long FeedbackId { get; set; }
    public long MessageId { get; set; }
    public long? UserId { get; set; }
    public byte Rating { get; set; }
    public string? Comment { get; set; }
    public DateTime CreatedAt { get; set; }
    public CustomerAIMessage Message { get; set; } = null!;
}
