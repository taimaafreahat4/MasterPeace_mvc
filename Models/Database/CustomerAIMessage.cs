namespace StockMind.Models.Database;

public sealed class CustomerAIMessage
{
    public long MessageId { get; set; }
    public long ConversationId { get; set; }
    public string Role { get; set; } = null!;
    public string Content { get; set; } = null!;
    public string? Intent { get; set; }
    public string? Model { get; set; }
    public string Status { get; set; } = "completed";
    public DateTime CreatedAt { get; set; }
    public CustomerAIConversation Conversation { get; set; } = null!;
    public ICollection<CustomerAIAttachment> Attachments { get; set; } = new List<CustomerAIAttachment>();
    public ICollection<CustomerAIProductResult> ProductResults { get; set; } = new List<CustomerAIProductResult>();
    public ICollection<CustomerAIGeneratedImage> GeneratedImages { get; set; } = new List<CustomerAIGeneratedImage>();
}
