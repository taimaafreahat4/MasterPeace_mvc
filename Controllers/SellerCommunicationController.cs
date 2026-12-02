using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StockMind.Data;
using StockMind.Models;
using StockMind.Models.Database;

namespace StockMind.Controllers;

[Authorize(Roles = "seller")]
public sealed class SellerCommunicationController(StockMindDb db) : StockController
{
    private static readonly string[] Categories = ["General Inquiry", "Commission Clarification", "Monthly Settlement",
        "Payment Issue", "Product Issue", "Order Issue", "Store Issue", "Policy Violation", "AI Subscription Issue", "Other"];

    public async Task<IActionResult> Index()
    {
        var seller = await db.SellerProfiles.Include(x => x.User).SingleAsync(x => x.UserId == UserId);
        var conversations = await db.SellerConversations.AsNoTracking().Where(x => x.SellerId == seller.SellerId)
            .OrderByDescending(x => x.UpdatedAt).ToListAsync();
        var ids = conversations.Select(x => x.ConversationId).ToArray();
        var last = await db.SellerConversationMessages.AsNoTracking().Where(x => ids.Contains(x.ConversationId))
            .GroupBy(x => x.ConversationId).Select(g => new { Id = g.Key, Message = g.OrderByDescending(m => m.SentAt).First() }).ToListAsync();
        var unread = await db.SellerConversationMessages.AsNoTracking().Where(x => ids.Contains(x.ConversationId)
            && x.SenderRole == "admin" && x.ReadBySellerAt == null).GroupBy(x => x.ConversationId)
            .Select(g => new { Id = g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Id, x => x.Count);
        var senderIds = last.Select(x => x.Message.SenderUserId).Distinct().ToArray();
        var senders = await db.Users.AsNoTracking().Where(x => senderIds.Contains(x.UserId)).ToDictionaryAsync(x => x.UserId, x => x.FullName);
        var rows = conversations.Select(c =>
        {
            var message = last.FirstOrDefault(x => x.Id == c.ConversationId)?.Message;
            return new ConversationInboxRow(c, seller.StoreName, seller.User.FullName, seller.User.Email,
                message is null ? null : senders.GetValueOrDefault(message.SenderUserId, "Stock Mind") + ": " + message.MessageContent,
                message?.SentAt, unread.GetValueOrDefault(c.ConversationId));
        }).ToList();
        ViewBag.Categories = Categories;
        return View(new SellerCommunicationPage(seller, rows));
    }

    public async Task<IActionResult> Thread(long id)
    {
        var seller = await db.SellerProfiles.Include(x => x.User).SingleAsync(x => x.UserId == UserId);
        var conversation = await db.SellerConversations.SingleOrDefaultAsync(x => x.ConversationId == id && x.SellerId == seller.SellerId);
        if (conversation is null) return NotFound();
        var unread = await db.SellerConversationMessages.Where(x => x.ConversationId == id && x.SenderRole == "admin" && x.ReadBySellerAt == null).ToListAsync();
        foreach (var message in unread) message.ReadBySellerAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        var messages = await (from message in db.SellerConversationMessages.AsNoTracking()
            join sender in db.Users.AsNoTracking() on message.SenderUserId equals sender.UserId
            where message.ConversationId == id orderby message.SentAt
            select new ConversationMessageView(message, sender.FullName)).ToListAsync();
        return View(new ConversationThreadView(conversation, seller.StoreName, seller.User.FullName, seller.User.Email, messages));
    }

    [HttpPost]
    public async Task<IActionResult> Start(StartSellerConversationForm form)
    {
        if (!ModelState.IsValid || !Categories.Contains(form.Category)) return BadRequest();
        var seller = await db.SellerProfiles.SingleAsync(x => x.UserId == UserId);
        var now = DateTime.UtcNow;
        var conversation = new SellerConversation { SellerId = seller.SellerId, Subject = form.Subject.Trim(),
            Category = form.Category, ConversationStatus = "Awaiting Admin Reply", CreatedAt = now, UpdatedAt = now };
        db.SellerConversations.Add(conversation);
        await db.SaveChangesAsync();
        db.SellerConversationMessages.Add(new() { ConversationId = conversation.ConversationId, SenderUserId = UserId,
            SenderRole = "seller", MessageContent = form.Message.Trim(), SentAt = now, ReadBySellerAt = now });
        var adminIds = await db.Users.Where(x => x.Role.RoleName == "admin" && x.AccountStatus == "active").Select(x => x.UserId).ToListAsync();
        foreach (var adminId in adminIds) db.Notifications.Add(new() { UserId = adminId, Title = "New seller message",
            Body = conversation.Subject, NotificationType = "seller-message" });
        await db.SaveChangesAsync();
        return RedirectToAction(nameof(Thread), new { id = conversation.ConversationId });
    }

    [HttpPost]
    public async Task<IActionResult> Reply(SellerConversationReplyForm form)
    {
        if (!ModelState.IsValid) return BadRequest();
        var seller = await db.SellerProfiles.SingleAsync(x => x.UserId == UserId);
        var conversation = await db.SellerConversations.SingleOrDefaultAsync(x => x.ConversationId == form.ConversationId && x.SellerId == seller.SellerId);
        if (conversation is null) return NotFound();
        var now = DateTime.UtcNow;
        conversation.ConversationStatus = "Awaiting Admin Reply";
        conversation.UpdatedAt = now;
        conversation.ArchivedAt = null;
        db.SellerConversationMessages.Add(new() { ConversationId = conversation.ConversationId, SenderUserId = UserId,
            SenderRole = "seller", MessageContent = form.Message.Trim(), SentAt = now, ReadBySellerAt = now });
        var adminIds = await db.Users.Where(x => x.Role.RoleName == "admin" && x.AccountStatus == "active").Select(x => x.UserId).ToListAsync();
        foreach (var adminId in adminIds) db.Notifications.Add(new() { UserId = adminId, Title = "Seller replied",
            Body = conversation.Subject, NotificationType = "seller-message" });
        await db.SaveChangesAsync();
        return RedirectToAction(nameof(Thread), new { id = form.ConversationId });
    }

    [HttpGet]
    public async Task<IActionResult> Poll(long id, DateTime? after)
    {
        var seller = await db.SellerProfiles.AsNoTracking().SingleAsync(x => x.UserId == UserId);
        if (!await db.SellerConversations.AnyAsync(x => x.ConversationId == id && x.SellerId == seller.SellerId)) return NotFound();
        var messages = await (from message in db.SellerConversationMessages
            join sender in db.Users on message.SenderUserId equals sender.UserId
            where message.ConversationId == id && (after == null || message.SentAt > after)
            orderby message.SentAt
            select new { message.MessageId, message.MessageContent, message.SenderRole, message.SentAt, Sender = sender.FullName })
            .ToListAsync();
        var unread = await db.SellerConversationMessages.Where(x => x.ConversationId == id && x.SenderRole == "admin" && x.ReadBySellerAt == null).ToListAsync();
        foreach (var message in unread) message.ReadBySellerAt = DateTime.UtcNow;
        if (unread.Count > 0) await db.SaveChangesAsync();
        return Json(messages);
    }
}
