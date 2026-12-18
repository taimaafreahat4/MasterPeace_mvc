using Microsoft.EntityFrameworkCore;
using StockMind.Models.Database;

namespace StockMind.Data;

public static class SellerSaleNotifications
{
    public static string Message(string name, long units, string orderNumber) =>
        $"{name} · Sold quantity: {units} · Order: {orderNumber}";

    public static IEnumerable<string> OrderMessages(string orderNumber, IEnumerable<(long ListingId, string Name, long Units)> items)
    {
        var header = $"Order {orderNumber}\n";
        var body = header;
        foreach (var group in items.GroupBy(i => new { i.ListingId, i.Name }).OrderBy(g => g.Key.ListingId))
        {
            var line = $"{group.Key.Name} · Sold quantity: {group.Sum(i => i.Units)}";
            if (body.Length + line.Length + 1 > 1000 && body != header)
            {
                yield return body;
                body = header;
            }
            body += (body == header ? "" : "\n") + line;
        }
        if (body != header) yield return body;
    }

    public static async Task SyncAsync(StockMindDb db, long userId, CancellationToken cancellationToken)
    {
        var sellerId = await db.SellerProfiles.Where(s => s.UserId == userId)
            .Select(s => (long?)s.SellerId).SingleOrDefaultAsync(cancellationToken);
        if (sellerId is null) return;
        var orderIds = await db.Orders.AsNoTracking()
            .Where(o => o.OrderStatus != "cancelled" && o.GuestEmail != RecommendationDemo.SimulatedSalesEmail
                && o.OrderItems.Any(i => i.SellerId == sellerId))
            .OrderByDescending(o => o.CreatedAt).ThenByDescending(o => o.OrderId)
            .Select(o => o.OrderId).Take(100).ToListAsync(cancellationToken);
        var rows = await db.OrderItems.AsNoTracking()
            .Where(i => i.SellerId == sellerId && orderIds.Contains(i.OrderId))
            .Select(i => new { i.Order.OrderNumber, i.Order.CreatedAt, i.ListingId, i.ProductNameSnapshot,
                i.Quantity, i.UnitsPerLot }).ToListAsync(cancellationToken);
        var messages = rows.GroupBy(i => i.OrderNumber)
            .SelectMany(g => OrderMessages(g.Key, g.Select(i =>
                (i.ListingId, i.ProductNameSnapshot, (long)i.Quantity * (i.UnitsPerLot ?? 1))))
                .Select(body => new { OrderNumber = g.Key, Body = body, CreatedAt = g.First().CreatedAt }))
            .ToArray();
        if (messages.Length == 0) return;
        var existing = await db.Notifications.Where(n => n.UserId == userId && n.NotificationType == "seller-sale")
            .Select(n => n.Body).ToListAsync(cancellationToken);
        bool HasMessage(string body, string number) => existing.Contains(body)
            || existing.Any(old => old.EndsWith($"Order: {number}", StringComparison.Ordinal));
        if (messages.All(m => HasMessage(m.Body, m.OrderNumber))) return;
        await using var transaction = await Commerce.Lock(db);
        existing = await db.Notifications.Where(n => n.UserId == userId && n.NotificationType == "seller-sale")
            .Select(n => n.Body).ToListAsync(cancellationToken);
        foreach (var message in messages.Where(m => !HasMessage(m.Body, m.OrderNumber)))
            db.Notifications.Add(new Notification { UserId = userId, Title = "Product sold", Body = message.Body, NotificationType = "seller-sale", CreatedAt = message.CreatedAt });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
