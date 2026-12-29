using Microsoft.EntityFrameworkCore;
using System.Runtime.CompilerServices;
using StockMind.Data;
using StockMind.Models.Database;

namespace StockMind.Services;

/// <summary>Queues in-app notifications for every active administrator.</summary>
public static class AdminNotifications
{
    public static async Task QueueAsync(StockMindDb db, string title, string body, string type,
        CancellationToken cancellationToken = default)
    {
        var section = Section(type);
        if (Recorded.GetValue(db, static _ => new RecordedSections()).Activities.Contains(section))
        {
            // Prefer the existing, specific event (including its deep link) over the generic activity.
            var activity = db.Notifications.Local.Where(n => n.NotificationType == "admin-activity:" + section).ToList();
            if (activity.Count > 0)
            {
                foreach (var notification in activity)
                { notification.Title = title; notification.Body = body; notification.NotificationType = type; }
                return;
            }
        }
        Recorded.GetValue(db, static _ => new RecordedSections()).Explicit.Add(section);
        var adminIds = await db.Users.AsNoTracking()
            .Where(user => user.Role.RoleName == "admin" && user.AccountStatus == "active")
            .Select(user => user.UserId)
            .ToListAsync(cancellationToken);

        foreach (var adminId in adminIds)
            db.Notifications.Add(new Notification
            {
                UserId = adminId,
                Title = title,
                Body = body,
                NotificationType = type
            });
    }

    private sealed class RecordedSections
    {
        public HashSet<string> Explicit { get; } = [];
        public HashSet<string> Activities { get; } = [];
    }
    private static readonly ConditionalWeakTable<StockMindDb,RecordedSections> Recorded = new();
    public static string Section(string? type) => type switch
    {
        "account-registration" => "users", "seller-application" => "applications", "product-review" => "products",
        "order" => "orders", "subscription-payment" or "payment" => "finance",
        "seller-message" => "messages", "feedback-review" => "feedback", "delivery-receipt" => "deliveries",
        "contact-message" => "activity", "seller-payout" => "payouts",
        _ when type?.StartsWith("seller-message:",StringComparison.Ordinal) == true => "messages",
        _ when type?.StartsWith("admin-activity:",StringComparison.Ordinal) == true => type[15..],
        _ => "activity"
    };
    public static string? SidebarSection(string controller,string action) => (controller,action) switch
    {
        ("Profile","Notifications") => "all", ("Admin","Users") => "users", ("AdminVerification",_) => "applications",
        ("Admin","Products") => "products", ("Orders",_) => "orders", ("FinancialReports",_) => "finance",
        ("SellerPayouts",_) => "payouts", ("StoreReports",_) => "sales", ("AdminCommunication",_) => "messages",
        ("Admin","Support") => "feedback", ("Delivery",_) => "deliveries", _ => null
    };
    public static string Destination(string section) => section switch
    {
        "users" => "/Admin/Users", "applications" => "/AdminVerification?status=all", "products" => "/Admin/Products",
        "orders" => "/Orders/AdminList", "finance" => "/FinancialReports", "payouts" => "/SellerPayouts",
        "sales" => "/StoreReports", "messages" => "/AdminCommunication", "feedback" => "/Admin/Support",
        "deliveries" => "/Delivery/Admin", _ => "/Profile/Notifications"
    };
    public static async Task QueueActivityAsync(StockMindDb db,string section,string title,string body,CancellationToken ct)
    {
        var recorded = Recorded.GetValue(db, static _ => new RecordedSections());
        if (recorded.Explicit.Contains(section) || recorded.Activities.Contains(section)) return;
        var admins = await db.Users.AsNoTracking().Where(u => u.Role.RoleName == "admin" && u.AccountStatus == "active")
            .Select(u => u.UserId).ToListAsync(ct);
        if (db.Notifications.Local.Any(n => admins.Contains(n.UserId) && Section(n.NotificationType) == section))
        { recorded.Explicit.Add(section); return; }
        foreach (var id in admins) db.Notifications.Add(new Notification
        { UserId=id,Title=title,Body=body,NotificationType="admin-activity:"+section,CreatedAt=DateTime.UtcNow });
        recorded.Activities.Add(section);
    }
}
