using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace StockMind.Data;

public sealed class RevenueMaintenanceHostedService(
    IServiceScopeFactory scopeFactory,
    ILogger<RevenueMaintenanceHostedService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(12));
        do
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var accounting = scope.ServiceProvider.GetRequiredService<CommissionAccountingService>();
                await accounting.ReconcileAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception exception)
            {
                logger.LogError(exception, "Revenue ledger reconciliation failed; the next scheduled pass will retry.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
