using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StockMind.Data;

namespace StockMind.Components;

public sealed class SellerUnreadMessagesViewComponent(StockMindDb db) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync()
    {
        if (!long.TryParse(HttpContext.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
            || !HttpContext.User.IsInRole("seller")) return Content(string.Empty);
        var sellerId = await db.SellerProfiles.AsNoTracking().Where(x => x.UserId == userId)
            .Select(x => (long?)x.SellerId).SingleOrDefaultAsync();
        if (sellerId is null) return Content(string.Empty);
        var count = await db.SellerConversationMessages.AsNoTracking().Where(x => x.SenderRole == "admin"
            && x.ReadBySellerAt == null && db.SellerConversations.Any(c => c.ConversationId == x.ConversationId && c.SellerId == sellerId))
            .CountAsync();
        return count > 0 ? View("Default", count) : Content(string.Empty);
    }
}
