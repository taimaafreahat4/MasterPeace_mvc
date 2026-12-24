using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using StockMind.Services;
using Xunit;

namespace StockMind.PasswordRecovery.Tests;

public sealed class DeliveryMaintenanceShutdownTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StoppingAnIdleWorkerCompletesWithoutCancellationException(bool scheduledDelivery)
    {
        using var provider = new ServiceCollection().BuildServiceProvider();
        var scopes = provider.GetRequiredService<IServiceScopeFactory>();
        using BackgroundService worker = scheduledDelivery
            ? new TestDelivery(scopes, NullLogger<TestDelivery>.Instance)
            : new DeliveryMaintenance(scopes, NullLogger<DeliveryMaintenance>.Instance);

        await worker.StartAsync(CancellationToken.None);
        var execution = worker.ExecuteTask!;
        await worker.StopAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(execution.IsCompleted);
        Assert.False(execution.IsFaulted, execution.Exception?.ToString());
        if (execution.IsCompletedSuccessfully) await execution;
    }
}
