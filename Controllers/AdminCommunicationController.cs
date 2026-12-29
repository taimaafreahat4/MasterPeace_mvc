using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StockMind.Data;
using StockMind.Models;

namespace StockMind.Controllers;

[Authorize(Roles = "admin")]
public sealed class AdminCommunicationController(StockMindDb db) : StockController
{
    private static readonly string[] Categories = ["General Inquiry", "Commission Clarification", "Monthly Settlement",
        "Payment Issue", "Product Issue", "Order Issue", "Store Issue", "Policy Violation", "AI Subscription Issue", "Other"];
    private static readonly string[] Statuses = ["Open", "Awaiting Admin Reply", "Awaiting Seller Reply", "Resolved", "Closed"];

    public async Task<IActionResult> Index(string? q, string? status)
    {
        q = q?.Trim();
        // Search and display are assembled from the authoritative conversation, store, and user rows.
        var conversations = await db.SellerConversations.AsNoTracking().OrderByDescending(x => x.UpdatedAt).Take(500).ToListAsync();
        var sellerIds = conversations.Select(x => x.SellerId).Distinct().ToArray();
        var sellers = await db.SellerProfiles.AsNoTracking().Include(x => x.User).Where(x => sellerIds.Contains(x.SellerId)).ToDictionaryAsync(x => x.SellerId);
        var ids = conversations.Select(x => x.ConversationId).ToArray();
        var latest = await db.SellerConversationMessages.AsNoTracking().Where(x => ids.Contains(x.ConversationId))
            .GroupBy(x => x.ConversationId).Select(g => new { Id = g.Key, Message = g.OrderByDescending(m => m.SentAt).First() }).ToListAsync();
        var unread = await db.SellerConversationMessages.AsNoTracking().Where(x => ids.Contains(x.ConversationId)
            && x.SenderRole == "seller" && x.ReadByAdminAt == null).GroupBy(x => x.ConversationId)
            .Select(g => new { Id = g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Id, x => x.Count);
        var latestIds = latest.Select(x => x.Message.SenderUserId).Distinct().ToArray();
        var names = await db.Users.AsNoTracking().Where(x => latestIds.Contains(x.UserId)).ToDictionaryAsync(x => x.UserId, x => x.FullName);
        var rows = conversations.Where(c => (string.IsNullOrEmpty(status) || c.ConversationStatus == status)
                && (string.IsNullOrEmpty(q) || c.Subject.Contains(q) || sellers.TryGetValue(c.SellerId, out var s)
                    && (s.StoreName.Contains(q) || s.User.FullName.Contains(q) || s.User.Email.Contains(q))))
            .Select(c =>
            {
                sellers.TryGetValue(c.SellerId, out var seller);
                var last = latest.FirstOrDefault(x => x.Id == c.ConversationId)?.Message;
                return new ConversationInboxRow(c, seller?.StoreName ?? "Store", seller?.User.FullName ?? "Seller",
                    seller?.User.Email ?? "", last is null ? null : names.GetValueOrDefault(last.SenderUserId, "Member") + ": " + last.MessageContent,
                    last?.SentAt, unread.GetValueOrDefault(c.ConversationId));
            }).ToList();
        ViewBag.Query = q;
        ViewBag.Status = status;
        ViewBag.Statuses = Statuses;
        ViewBag.Categories = Categories;
        ViewBag.Sellers = await db.SellerProfiles.AsNoTracking().OrderBy(s => s.StoreName)
            .Select(s => new { s.SellerId, s.StoreName }).ToListAsync();
        return View(rows);
    }

    public async Task<IActionResult> Thread(long id)
    {
        var conversation = await db.SellerConversations.SingleOrDefaultAsync(x => x.ConversationId == id);
        if (conversation is null) return NotFound();
        conversation.AssignedAdminUserId = UserId;
        var now = DateTime.UtcNow;
        var unread = await db.SellerConversationMessages.Where(x => x.ConversationId == id && x.SenderRole == "seller" && x.ReadByAdminAt == null).ToListAsync();
        foreach (var message in unread) message.ReadByAdminAt = now;
        await db.SaveChangesAsync();
        await MarkConversationNotificationsReadAsync(id, conversation.Subject);
        var seller = await db.SellerProfiles.AsNoTracking().Include(x => x.User).SingleAsync(x => x.SellerId == conversation.SellerId);
        var messages = await (from message in db.SellerConversationMessages.AsNoTracking()
            join sender in db.Users.AsNoTracking() on message.SenderUserId equals sender.UserId
            where message.ConversationId == id orderby message.SentAt
            select new ConversationMessageView(message, sender.FullName)).ToListAsync();
        ViewBag.Statuses = Statuses;
        return View(new ConversationThreadView(conversation, seller.StoreName, seller.User.FullName, seller.User.Email, messages));
    }

    [HttpPost]
    public async Task<IActionResult> Start(StartSellerConversationForm form)
    {
        if (!ModelState.IsValid || !Categories.Contains(form.Category)) return BadRequest();
        var seller = await db.SellerProfiles.Include(x => x.User).SingleOrDefaultAsync(x => x.SellerId == form.SellerId);
        if (seller is null) return NotFound();
        var now = DateTime.UtcNow;
        var conversation = new Models.Database.SellerConversation { SellerId = seller.SellerId, AssignedAdminUserId = UserId,
            Subject = form.Subject.Trim(), Category = form.Category, ConversationStatus = "Awaiting Seller Reply", CreatedAt = now, UpdatedAt = now };
        db.SellerConversations.Add(conversation);
        await db.SaveChangesAsync();
        db.SellerConversationMessages.Add(new() { ConversationId = conversation.ConversationId, SenderUserId = UserId,
            SenderRole = "admin", MessageContent = form.Message.Trim(), SentAt = now, ReadByAdminAt = now });
        db.Notifications.Add(new() { UserId = seller.UserId, Title = "Message from Stock Mind",
            Body = conversation.Subject, NotificationType = "seller-message" });
        await db.SaveChangesAsync();
        return RedirectToAction(nameof(Thread), new { id = conversation.ConversationId });
    }

    [HttpPost]
    public async Task<IActionResult> Reply(SellerConversationReplyForm form)
    {
        if (!ModelState.IsValid) return BadRequest();
        var conversation = await db.SellerConversations.SingleOrDefaultAsync(x => x.ConversationId == form.ConversationId);
        if (conversation is null) return NotFound();
        var seller = await db.SellerProfiles.Include(x => x.User).SingleAsync(x => x.SellerId == conversation.SellerId);
        var now = DateTime.UtcNow;
        conversation.AssignedAdminUserId = UserId;
        conversation.ConversationStatus = "Awaiting Seller Reply";
        conversation.UpdatedAt = now;
        conversation.ArchivedAt = null;
        db.SellerConversationMessages.Add(new() { ConversationId = conversation.ConversationId, SenderUserId = UserId,
            SenderRole = "admin", MessageContent = form.Message.Trim(), SentAt = now, ReadByAdminAt = now });
        db.Notifications.Add(new() { UserId = seller.UserId, Title = "New Stock Mind message",
            Body = conversation.Subject, NotificationType = "seller-message" });
        await db.SaveChangesAsync();
        return RedirectToAction(nameof(Thread), new { id = form.ConversationId });
    }

    [HttpPost]
    public async Task<IActionResult> SetStatus(long id, string status)
    {
        if (!Statuses.Contains(status)) return BadRequest();
        var conversation = await db.SellerConversations.SingleOrDefaultAsync(x => x.ConversationId == id);
        if (conversation is null) return NotFound();
        conversation.ConversationStatus = status;
        conversation.AssignedAdminUserId = UserId;
        conversation.UpdatedAt = DateTime.UtcNow;
        conversation.ArchivedAt = status == "Closed" ? DateTime.UtcNow : null;
        await db.SaveChangesAsync();
        return RedirectToAction(nameof(Thread), new { id });
    }

    [HttpGet]
    public async Task<IActionResult> Poll(long id, DateTime? after)
    {
        var subject = await db.SellerConversations.Where(x => x.ConversationId == id).Select(x => x.Subject).SingleOrDefaultAsync();
        if (subject is null) return NotFound();
        var messages = await (from message in db.SellerConversationMessages
            join sender in db.Users on message.SenderUserId equals sender.UserId
            where message.ConversationId == id && (after == null || message.SentAt > after)
            orderby message.SentAt
            select new { message.MessageId, message.MessageContent, message.SenderRole, message.SentAt, Sender = sender.FullName })
            .ToListAsync();
        var now = DateTime.UtcNow;
        var unread = await db.SellerConversationMessages.Where(x => x.ConversationId == id && x.SenderRole == "seller" && x.ReadByAdminAt == null).ToListAsync();
        foreach (var item in unread) item.ReadByAdminAt = now;
        if (unread.Count > 0) await db.SaveChangesAsync();
        await MarkConversationNotificationsReadAsync(id, subject);
        return Json(messages);
    }

    private Task<int> MarkConversationNotificationsReadAsync(long id, string subject)
        => db.Notifications.Where(notification => notification.UserId == UserId && !notification.IsRead
                && (notification.NotificationType == $"seller-message:{id}"
                    || notification.NotificationType == "seller-message" && notification.Body == subject))
            .ExecuteUpdateAsync(update => update.SetProperty(notification => notification.IsRead, true));
}
