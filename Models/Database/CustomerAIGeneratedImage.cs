namespace StockMind.Models.Database;

public sealed class CustomerAIGeneratedImage
{
    public long GeneratedImageId { get; set; }
    public long MessageId { get; set; }
    public string StorageKey { get; set; } = null!;
    public string Prompt { get; set; } = null!;
    public string Model { get; set; } = null!;
    public DateTime CreatedAt { get; set; }
    public CustomerAIMessage Message { get; set; } = null!;
}
