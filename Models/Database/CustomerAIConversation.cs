namespace StockMind.Models.Database;

public sealed class CustomerAIConversation
{
    public long ConversationId { get; set; }
    public long? UserId { get; set; }
    public string? GuestSessionId { get; set; }
    public string Title { get; set; } = "New conversation";
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public bool IsArchived { get; set; }
    public ICollection<CustomerAIMessage> Messages { get; set; } = new List<CustomerAIMessage>();
}
