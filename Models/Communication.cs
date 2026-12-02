using System.ComponentModel.DataAnnotations;
using StockMind.Models.Database;

namespace StockMind.Models;

public sealed class StartSellerConversationForm
{
    [Required] public long SellerId { get; set; }
    [Required, StringLength(180, MinimumLength = 3)] public string Subject { get; set; } = "";
    [Required, StringLength(32)] public string Category { get; set; } = "General Inquiry";
    [Required, StringLength(4000, MinimumLength = 1)] public string Message { get; set; } = "";
}

public sealed class SellerConversationReplyForm
{
    [Required] public long ConversationId { get; set; }
    [Required, StringLength(4000, MinimumLength = 1)] public string Message { get; set; } = "";
}

public sealed record ConversationInboxRow(SellerConversation Conversation, string StoreName,
    string SellerName, string SellerEmail, string? LastMessage, DateTime? LastMessageAt,
    int UnreadCount);

public sealed record ConversationMessageView(SellerConversationMessage Message, string SenderName);

public sealed record ConversationThreadView(SellerConversation Conversation, string StoreName,
    string SellerName, string SellerEmail, IReadOnlyList<ConversationMessageView> Messages,
    StartSellerConversationForm? NewConversation = null,
    IReadOnlyList<(long Id, string Store)>? Sellers = null);

public sealed record SellerCommunicationPage(SellerProfile Seller, IReadOnlyList<ConversationInboxRow> Conversations);
