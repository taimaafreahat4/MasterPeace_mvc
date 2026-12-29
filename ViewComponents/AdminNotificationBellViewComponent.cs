using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StockMind.Data;

namespace StockMind.ViewComponents;

public sealed class AdminNotificationBellViewComponent(StockMindDb db, IConfiguration configuration) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync()
    {
        if (!long.TryParse(UserClaimsPrincipal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return View(0);

        var afterId = configuration.GetValue<long>("AdminNotifications:AfterId");
        var unread = await db.Notifications.AsNoTracking().Where(n => n.NotificationId > afterId)
            .CountAsync(notification => notification.UserId == userId && !notification.IsRead);
        return View(unread);
    }
}
