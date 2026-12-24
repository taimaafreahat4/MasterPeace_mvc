using Microsoft.EntityFrameworkCore;
using StockMind.Data;
namespace StockMind.Services;
public sealed class DeliveryMaintenance(IServiceScopeFactory scopes,ILogger<DeliveryMaintenance> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromMinutes(1));
        // Disposing the timer completes an idle wait normally when the host stops.
        using var stopTimer = stoppingToken.Register(static state => ((PeriodicTimer)state!).Dispose(), timer);
        while(await timer.WaitForNextTickAsync()){
            try{
                await using var scope=scopes.CreateAsyncScope();
                var db=scope.ServiceProvider.GetRequiredService<StockMindDb>();
                var mail=scope.ServiceProvider.GetRequiredService<IDeliveryEmailSender>();
                var config=scope.ServiceProvider.GetRequiredService<IConfiguration>();
                var origin=config["DeliverySignature:PublicOrigin"]?.TrimEnd('/');
                if(!Uri.TryCreate(origin,UriKind.Absolute,out var uri)||(uri.Scheme!="https"&&!uri.IsLoopback))continue;
                await using var tx=await Commerce.Lock(db);
                var pending=await db.DeliveryEmails.Where(m=>m.SentAtUtc==null && m.Attempts<10
                    && (m.NextAttemptAtUtc==null||m.NextAttemptAtUtc<=DateTime.UtcNow)).OrderBy(m=>m.Id).Take(5).ToListAsync(stoppingToken);
                foreach(var row in pending){row.Attempts++;row.NextAttemptAtUtc=DateTime.UtcNow.AddMinutes(Math.Min(60,row.Attempts*5));}
                await db.SaveChangesAsync(stoppingToken);await tx.CommitAsync(stoppingToken);
                foreach(var row in pending){
                    var address=await db.Users.Where(u=>u.UserId==row.UserId).Select(u=>u.Email).SingleAsync(stoppingToken);
                    var receipt=await db.DeliveryReceipts.Where(r=>r.Id==row.ReceiptId).Select(r=>new{r.OrderId}).SingleAsync(stoppingToken);
                    try{
                        await mail.SendDeliveryAsync(address,"StockMind receipt confirmed | تم تأكيد الاستلام",
                            $"You confirmed receipt of order #{receipt.OrderId}. Not you? Report it here:\n{origin}/Delivery/Confirm?orderId={receipt.OrderId}\nتم تأكيد الاستلام. إذا لم تكن أنت، أبلغ الأدمن من الرابط.",stoppingToken);
                        row.SentAtUtc=DateTime.UtcNow;
                    }catch(Exception ex)when(!stoppingToken.IsCancellationRequested && ex is (System.Net.Mail.SmtpException or InvalidOperationException or OperationCanceledException)){
                        logger.LogWarning("Delivery confirmation email will be retried.");
                    }
                }
                await db.SaveChangesAsync(stoppingToken);
                await db.DeliveryOtps.Where(o=>o.CreatedAtUtc<DateTime.UtcNow.AddDays(-7)).ExecuteDeleteAsync(stoppingToken);
            }catch(OperationCanceledException)when(stoppingToken.IsCancellationRequested){
                break;
            }catch(Exception)when(!stoppingToken.IsCancellationRequested){
                logger.LogWarning("Delivery maintenance could not complete. Check database and mail availability.");
            }
        }
    }
}
