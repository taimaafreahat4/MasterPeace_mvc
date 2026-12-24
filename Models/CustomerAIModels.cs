using Microsoft.AspNetCore.Http;

namespace StockMind.Models;

public static class CustomerAIIntents
{
    public const string GeneralChat = "GENERAL_CHAT";
    public const string PersonalQuestion = "PERSONAL_QUESTION";
    public const string WebsiteHelp = "WEBSITE_HELP";
    public const string ProductSearch = "PRODUCT_SEARCH";
    public const string ImageAnalysis = "IMAGE_ANALYSIS";
    public const string ImageProductSearch = "IMAGE_PRODUCT_SEARCH";
    public const string ProductComparison = "PRODUCT_COMPARISON";
    public const string ShoppingRecommendation = "SHOPPING_RECOMMENDATION";
    public const string OutfitRecommendation = "OUTFIT_RECOMMENDATION";
    public const string ImageGeneration = "IMAGE_GENERATION";
    public const string CustomerOrderStatus = "CUSTOMER_ORDER_STATUS";
    public const string SellerWorkspace = "SELLER_WORKSPACE";
    public const string OutsideStockMind = "OUTSIDE_STOCKMIND";
    public const string AddToCart = "ADD_TO_CART";
    public const string AddToFavorites = "ADD_TO_FAVORITES";
    public const string AddToCartAndFavorites = "ADD_TO_CART_AND_FAVORITES";
    public const string UpdateCartQuantity = "UPDATE_CART_QUANTITY";
    public const string SellerListingDraft = "SELLER_LISTING_DRAFT";
    public const string FollowUp = "FOLLOW_UP";
}

public sealed class CustomerAIOptions
{
    public bool Enabled { get; set; } = true;
    public CustomerAIGeminiOptions Gemini { get; set; } = new();
    public CustomerAINemotronOptions Nemotron { get; set; } = new();
    public CustomerAIFluxOptions Flux { get; set; } = new();
    public CustomerAIVisualSearchOptions VisualSearch { get; set; } = new();
    public CustomerAISecurityOptions Security { get; set; } = new();
}

public sealed class CustomerAIGeminiOptions
{
    public string Model { get; set; } = "gemini-3.5-flash-lite";
    public string? ApiKey { get; set; }
    public int MaxTokens { get; set; } = 4096;
    public int TimeoutSeconds { get; set; } = 60;
}

public sealed class CustomerAINemotronOptions
{
    public string Model { get; set; } = "nvidia/nemotron-3.5-super-vl-120b-a12b";
    public string BaseUrl { get; set; } = "https://integrate.api.nvidia.com/v1/";
    public string? ApiKey { get; set; }
    public int MaxTokens { get; set; } = 1200;
    public decimal Temperature { get; set; } = 0.7m;
    public int TimeoutSeconds { get; set; } = 120;
}

public sealed class CustomerAIFluxOptions
{
    public string Model { get; set; } = "black-forest-labs/flux.2-klein-4b";
    public string Endpoint { get; set; } = "https://ai.api.nvidia.com/v1/genai/black-forest-labs/flux.2-klein-4b";
    public string? ApiKey { get; set; }
    public int TimeoutSeconds { get; set; } = 180;
}

public sealed class CustomerAIVisualSearchOptions
{
    public bool Enabled { get; set; } = true;
    public int MaxProductResults { get; set; } = 6;
}

public sealed class CustomerAISecurityOptions
{
    public int MaxUploadSizeMb { get; set; } = 10;
    public int MaxConversationContextMessages { get; set; } = 20;
    public int GuestConversationDays { get; set; } = 7;
}

public sealed class CustomerChatRequest
{
    public long? ConversationId { get; set; }
    public string Message { get; set; } = "";
    public IFormFile? Image { get; set; }
    public string? UiLanguage { get; set; }
    public bool VoiceTurn { get; set; }
    public long? PageListingId { get; set; }
    public long? ReferencedListingId { get; set; }
}

public sealed class CustomerImageGenerateRequest
{
    public string Prompt { get; set; } = "";
    public string? ConversationId { get; set; }
}

public sealed class CustomerAIFeedbackRequest
{
    public long MessageId { get; set; }
    public byte Rating { get; set; }
    public string? Comment { get; set; }
}

public sealed record CustomerProductCard(long ListingId, long ProductId, string Name, string Category,
    string Store, decimal Price, string Currency, string ImageUrl, string ProductUrl, bool IsAvailable,
    IReadOnlyList<string> MatchReasons, string? Match = null, int? StockUnits = null,
    int? MinimumQuantity = null, bool WholeLot = false, int? LotUnits = null);

public sealed record CustomerGeneratedImage(string Url, string Prompt, string Model, bool IsAiGenerated);
public sealed record CustomerUploadedImage(string Url);
public sealed record CustomerCatalogCategory(int Id, string Name, string Url);
public sealed record CustomerChatLink(string Label, string Url);

public sealed record CustomerCartCommand(string Operation, int? Quantity, bool RequireExisting);

public sealed record CustomerListingDraft(string Name, string Description, decimal? Price, int? Quantity,
    bool? WholeLot, string? Condition, int? CategoryId = null, string? Category = null);

public sealed record CopilotChange(long ProductId, long? ListingId, string Name, decimal Before, decimal After,
    int? Quantity = null, long? LocationId = null, bool WholeLot = false);
public sealed record CopilotProposal(string Kind, string Title, IReadOnlyList<CopilotChange> Changes,
    CustomerListingDraft? Listing = null, bool Ready = true, string? Missing = null, string? ImageUrl = null);
public sealed record CopilotActionRequest(long MessageId, bool Undo = false);

public sealed record CustomerChatResponse(long ConversationId, long MessageId, string Intent, string Message,
    IReadOnlyList<CustomerProductCard> Products, IReadOnlyList<CustomerGeneratedImage> GeneratedImages,
    IReadOnlyList<string> SuggestedActions, string Status, string? Notice = null,
    CustomerUploadedImage? UploadedImage = null, IReadOnlyList<CustomerCatalogCategory>? Categories = null,
    IReadOnlyList<CustomerChatLink>? Links = null, long? AutoApplyListingId = null, CustomerCartCommand? CartCommand = null,
    CustomerListingDraft? ListingDraft = null, CopilotProposal? Proposal = null, string? NavigateUrl = null);

public sealed record CustomerConversationSummary(long ConversationId, string Title, DateTime UpdatedAt);
public sealed record CustomerConversationMessage(long MessageId, string Role, string Content, string? Intent, DateTime CreatedAt,
    IReadOnlyList<CustomerProductCard> Products, IReadOnlyList<CustomerGeneratedImage> GeneratedImages,
    IReadOnlyList<CustomerUploadedImage> Attachments);
public sealed record CustomerConversationDetail(long ConversationId, string Title, DateTime CreatedAt, DateTime UpdatedAt,
    IReadOnlyList<CustomerConversationMessage> Messages);

public sealed record CustomerVisualQuery(string Description, string? ModelCode, IReadOnlyList<int> CategoryIds,
    IReadOnlyList<string> ProductTypes, IReadOnlyList<string> SearchTerms, IReadOnlyList<string> Attributes);
