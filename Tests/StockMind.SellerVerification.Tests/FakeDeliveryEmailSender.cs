using StockMind.Services;

namespace StockMind.PasswordRecovery.Tests;

internal sealed class FakeDeliveryEmailSender : IDeliveryEmailSender
{
    public List<string> Bodies { get; } = [];
    public Task SendDeliveryAsync(string recipient, string subject, string body, CancellationToken ct)
    {
        Bodies.Add(body);
        return Task.CompletedTask;
    }
}
