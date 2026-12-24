using Microsoft.EntityFrameworkCore;
using StockMind.Data;
using StockMind.Models.Database;

namespace StockMind.Services;

public sealed class TestDelivery(IServiceScopeFactory scopes, ILogger<TestDelivery> logger) : BackgroundService
{
    public const string Scheduled = "Test delivery scheduled for one minute.";
    public const string Completed = "Test shipment delivered.";

    public static bool IsScheduled(Order order) => order.EstimatedDeliveryAt is DateTime eta
        && order.Shipments.Any(s => s.ShipmentEvents.Any(e => e.EventDescription == Scheduled && e.OccurredAt.AddMinutes(1) == eta));

    internal static IQueryable<Order> DueOrders(StockMindDb db, DateTime now) =>
        db.Orders.Where(o => (o.OrderStatus == "processing" || o.OrderStatus == "shipped")
            && o.EstimatedDeliveryAt <= now
            && o.Shipments.Any(s => s.ShipmentStatus == "processing" || s.ShipmentStatus == "shipped")
            && o.Shipments.Any(s => s.ShipmentEvents.Any(e =>
                e.EventDescription == Scheduled && e.OccurredAt.AddMinutes(1) == o.EstimatedDeliveryAt)));

    internal static void Complete(Order order, DateTime now)
    {
        foreach (var shipment in order.Shipments.Where(s => s.ShipmentStatus is "processing" or "shipped"))
        {
            shipment.ShippedAt ??= now;
            shipment.DeliveredAt = now;
            shipment.ShipmentStatus = "delivered";
            shipment.ShipmentEvents.Add(new() { Status = "delivered", EventDescription = Completed, OccurredAt = now });
        }
        if (order.Shipments.All(s => s.ShipmentStatus == "delivered"))
            order.OrderStatus = "delivered";
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(3));
        using var stopTimer = stoppingToken.Register(static state => ((PeriodicTimer)state!).Dispose(), timer);
        while (await timer.WaitForNextTickAsync())
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<StockMindDb>();
                var now = DateTime.UtcNow;
                var orders = DueOrders(db, now);
                if (!await orders.AnyAsync(stoppingToken)) continue;

                await using var transaction = await Commerce.Lock(db);
                var due = await orders.OrderBy(o => o.EstimatedDeliveryAt).Take(25)
                    .Include(o => o.Shipments).AsSplitQuery().ToListAsync(stoppingToken);
                foreach (var order in due) Complete(order, now);
                await db.SaveChangesAsync(stoppingToken);
                await transaction.CommitAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Could not complete scheduled test deliveries. The next check will retry.");
            }
        }
    }
}
