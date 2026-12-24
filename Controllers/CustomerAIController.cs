using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using StockMind.Data;
using StockMind.Models;
using StockMind.Models.Database;
using StockMind.Services;

namespace StockMind.Controllers;

[AllowAnonymous]
[Route("api/customer-ai")]
public sealed class CustomerAIController(CustomerAIService ai, CustomerAIStorageService storage, StockMindDb db,
    IOptions<CustomerAIOptions> options, CustomerChatClient chat) : StockController
{
    private readonly CustomerAIOptions settings = options.Value;

    [HttpGet("status")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public IActionResult Status() => Json(new { enabled = settings.Enabled, chatConfigured = ai.IsChatConfigured, role = ViewerRole,
        imageGenerationConfigured = ai.FluxConfigured, voiceConfigured = settings.Enabled && chat.VoiceConfigured,
        chatModel = ai.ChatModel, imageModel = ai.FluxModel });

    [HttpPost("messages/{id:long}/voice"), EnableRateLimiting("customer-ai-voice")]
    public async Task<IActionResult> Voice(long id, CancellationToken cancellationToken)
    {
        if (!settings.Enabled || !chat.VoiceConfigured) return StatusCode(503);
        var userId = SignedInUserId();
        var guestId = GuestSessionId();
        var text = await db.CustomerAIMessages.AsNoTracking()
            .Where(m => m.MessageId == id && m.Role == "assistant" && !m.Conversation.IsArchived
                && (userId.HasValue ? m.Conversation.UserId == userId
                    : m.Conversation.UserId == null && m.Conversation.GuestSessionId == guestId))
            .Select(m => m.Content)
            .SingleOrDefaultAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(text)) return NotFound();
        try
        {
            var audio = await chat.SpeakAsync(text[..Math.Min(text.Length, 1500)], cancellationToken);
            if (audio is not { Length: > 0 }) return StatusCode(502);
            Response.Headers.CacheControl = "no-store";
            return File(audio, "audio/wav");
        }
        catch (HttpRequestException) { return StatusCode(502); }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { return StatusCode(504); }
    }

    [HttpPost("chat"), RequestSizeLimit(12_000_000)]
    public async Task<IActionResult> Chat([FromForm] CustomerChatRequest request, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid) return BadRequest();
        try
        {
            var userId = SignedInUserId();
            var role = ViewerRole;
            var guestCart = userId.HasValue && role is "buyer" or "seller" ? [] : CartController.GuestCartListingIds(HttpContext.Session);
            var answer = await ai.ChatAsync(request, userId, role, GuestSessionId(), guestCart, cancellationToken);
            if (answer.Proposal is not null && role == "seller" && userId.HasValue)
                HttpContext.Session.SetString($"copilot:{userId}:{answer.MessageId}", System.Text.Json.JsonSerializer.Serialize(answer.Proposal));
            return Ok(answer);
        }
        catch (InvalidOperationException ex) { return BadRequest(new { status = "error", message = ex.Message }); }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.TooManyRequests)
        {
            return StatusCode(429, new { status = "error", message = "The AI service is busy. Try again shortly." });
        }
        catch (HttpRequestException) { return StatusCode(503, new { status = "error", message = "The AI service is not available right now." }); }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return StatusCode(504, new { status = "error", message = "The AI service took too long to respond. Try again." });
        }
    }

    [HttpPost("copilot/confirm"), ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmCopilot([FromBody] CopilotActionRequest request, CancellationToken cancellationToken)
    {
        if (ViewerRole != "seller" || SignedInUserId() is not long userId) return Forbid();
        var json = HttpContext.Session.GetString($"copilot:{userId}:{request.MessageId}");
        if (json is null) return Conflict(new { message = "This preview has expired. Ask for a new preview." });
        var plan = System.Text.Json.JsonSerializer.Deserialize<CopilotProposal>(json);
        if (plan is null || !plan.Ready) return BadRequest(new { message = "Complete the preview first." });
        try
        {
            var url = await ai.ApplyCopilotAsync(userId, request.MessageId, plan, request.Undo, cancellationToken);
            return Ok(new { status = "completed", url, canUndo = !request.Undo && plan.Kind == "price" });
        }
        catch (InvalidOperationException ex) { return Conflict(new { message = ex.Message }); }
        catch (DbUpdateConcurrencyException) { return Conflict(new { message = "The data changed. Prepare a new preview." }); }
    }

    [HttpPost("images/generate")]
    public async Task<IActionResult> Generate([FromBody] CustomerImageGenerateRequest request, CancellationToken cancellationToken)
    {
        try
        {
            long? id = long.TryParse(request.ConversationId, out var value) ? value : null;
            return Ok(await ai.GenerateAsync(id, request.Prompt, SignedInUserId(), GuestSessionId(), cancellationToken));
        }
        catch (InvalidOperationException ex) { return BadRequest(new { status = "error", message = ex.Message }); }
    }

    [HttpGet("conversations")]
    public async Task<IActionResult> Conversations(CancellationToken cancellationToken)
    {
        var userId = SignedInUserId();
        var guestSessionId = GuestSessionId();
        if (userId is long id)
            await ImportGuestCustomerAIHistoryAsync(id, guestSessionId, cancellationToken);
        return Ok(await ai.ConversationsAsync(userId, guestSessionId, cancellationToken));
    }

    private async Task ImportGuestCustomerAIHistoryAsync(long userId, string guestSessionId, CancellationToken cancellationToken)
    {
        var conversations = await db.CustomerAIConversations
            .Where(conversation => conversation.UserId == null && conversation.GuestSessionId == guestSessionId)
            .ToListAsync(cancellationToken);
        if (conversations.Count == 0) return;

        foreach (var conversation in conversations)
        {
            conversation.UserId = userId;
            conversation.GuestSessionId = null;
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    [HttpGet("conversations/{id:long}")]
    public async Task<IActionResult> Conversation(long id, CancellationToken cancellationToken)
    {
        var conversation = await ai.ConversationAsync(id, SignedInUserId(), GuestSessionId(), cancellationToken);
        return conversation is null ? NotFound() : Ok(conversation);
    }

    [HttpDelete("conversations/{id:long}")]
    public async Task<IActionResult> DeleteConversation(long id, CancellationToken cancellationToken)
        => await ai.DeleteConversationAsync(id, SignedInUserId(), GuestSessionId(), cancellationToken) ? NoContent() : NotFound();

    [HttpPost("messages/feedback")]
    public async Task<IActionResult> Feedback([FromBody] CustomerAIFeedbackRequest request, CancellationToken cancellationToken)
    {
        try { await ai.SubmitFeedbackAsync(request, SignedInUserId(), GuestSessionId(), cancellationToken); return Ok(new { status = "saved" }); }
        catch (InvalidOperationException ex) { return BadRequest(new { status = "error", message = ex.Message }); }
    }

    [HttpGet("images/{*key}")]
    public async Task<IActionResult> Image(string key, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Contains("..", StringComparison.Ordinal)) return NotFound();
        var signedInUserId = SignedInUserId();
        var sessionId = GuestSessionId();
        var generated = await db.CustomerAIGeneratedImages.Include(x => x.Message).ThenInclude(x => x.Conversation)
            .SingleOrDefaultAsync(x => x.StorageKey == key, cancellationToken);
        var attachment = await db.CustomerAIAttachments.Include(x => x.Message).ThenInclude(x => x.Conversation)
            .SingleOrDefaultAsync(x => x.StorageKey == key, cancellationToken);
        var owner = generated?.Message.Conversation ?? attachment?.Message.Conversation;
        if (owner is null || owner.IsArchived
            || (signedInUserId is long id ? owner.UserId != id : owner.UserId is not null || owner.GuestSessionId != sessionId)) return NotFound();
        var path = storage.PathFor(key);
        if (!System.IO.File.Exists(path)) return NotFound();
        var extension = Path.GetExtension(path).ToLowerInvariant();
        var mime = extension == ".png" ? "image/png" : extension == ".webp" ? "image/webp" : "image/jpeg";
        Response.Headers.CacheControl = "private, no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
        return PhysicalFile(path, mime);
    }

    // The authentication cookie is validated against the current account before role claims are assigned.
    private string ViewerRole => User.FindFirstValue(ClaimTypes.Role) ?? "guest";
    private long? SignedInUserId() => User.Identity?.IsAuthenticated == true && long.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
    private string GuestSessionId()
    {
        var session = HttpContext.Session;
        if (SignedInUserId() is null && !session.TryGetValue("stockmind.customer-ai", out _))
            session.SetString("stockmind.customer-ai", "active");
        return session.Id;
    }
}
