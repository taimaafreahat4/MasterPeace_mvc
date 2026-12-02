using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StockMind.Data;

namespace StockMind.Components;

public sealed class AdminUnreadMessagesViewComponent(StockMindDb db) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync()
    {
        if (!long.TryParse(HttpContext.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
            || !HttpContext.User.IsInRole("admin")) return Content(string.Empty);
        var count = await db.SellerConversationMessages.AsNoTracking().CountAsync(x => x.SenderRole == "seller" && x.ReadByAdminAt == null);
        return View("Default", count);
    }
}
