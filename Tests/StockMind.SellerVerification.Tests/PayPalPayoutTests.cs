using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using StockMind.Models.Database;
using StockMind.Services;
using Xunit;

namespace StockMind.PasswordRecovery.Tests;

public sealed class PayPalPayoutTests
{
    [Theory]
    [InlineData("SUCCESS")]
    [InlineData("PENDING")]
    [InlineData("UNCLAIMED")]
    [InlineData("FAILED")]
    [InlineData("RETURNED")]
    public async Task ReadsIndividualTransferStatusAndVerifiesRecipient(string status)
    {
        var p = Payout();
        var handler = new FakeHandler(request => request.RequestUri!.AbsolutePath.EndsWith("token")
            ? "{\"access_token\":\"test-token\"}"
            : JsonSerializer.Serialize(new { batch_header = new { payout_batch_id = "batch-1", batch_status = "SUCCESS" },
                items = new[] { new { transaction_status = status, payout_item_id = "item-1",
                    payout_item = new { sender_item_id = p.Id.ToString("N"), receiver = p.RecipientEmail,
                        amount = new { value = "98.00", currency = "USD" } } } } }));
        var result = await Service(handler).CheckPayoutAsync(p, default);
        Assert.Equal(status, result.Status);
        Assert.Equal("item-1", result.ItemId);
        Assert.Equal(0, handler.PayoutPosts);
    }

    [Fact]
    public async Task RejectsSuccessForDifferentRecipient()
    {
        var p = Payout();
        var handler = new FakeHandler(request => request.RequestUri!.AbsolutePath.EndsWith("token")
            ? "{\"access_token\":\"test-token\"}"
            : JsonSerializer.Serialize(new { batch_header = new { payout_batch_id = "batch-1" }, items = new[] {
                new { transaction_status = "SUCCESS", payout_item_id = "item-1", payout_item = new {
                    sender_item_id = p.Id.ToString("N"), receiver = "someone-else@example.invalid",
                    amount = new { value = "98.00", currency = "USD" } } } } }));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Service(handler).CheckPayoutAsync(p, default));
    }

    [Fact]
    public async Task SendsFrozenAmountAndStableIdWithoutAutomaticRetries()
    {
        var p = Payout();
        var handler = new FakeHandler(request => request.RequestUri!.AbsolutePath.EndsWith("token")
            ? "{\"access_token\":\"test-token\"}" : "{\"batch_header\":{\"payout_batch_id\":\"batch-1\"}}");
        Assert.Equal("batch-1", await Service(handler).SendPayoutAsync(p, default));
        using var body = JsonDocument.Parse(handler.PayoutBody!);
        Assert.Equal("sm-" + p.Id.ToString("N"), body.RootElement.GetProperty("sender_batch_header").GetProperty("sender_batch_id").GetString());
        var item = body.RootElement.GetProperty("items")[0];
        Assert.Equal("98.00", item.GetProperty("amount").GetProperty("value").GetString());
        Assert.Equal(p.RecipientEmail, item.GetProperty("receiver").GetString());
        Assert.Equal(1, handler.PayoutPosts);
    }

    [Fact]
    public async Task NeverSendsToDemoOnlyEmailAddress()
    {
        var handler = new FakeHandler(_ => throw new Exception("Must not call PayPal"));
        var payout = Payout();
        payout.RecipientEmail = "seller@stockmind.example.invalid";
        await Assert.ThrowsAsync<InvalidOperationException>(() => Service(handler).SendPayoutAsync(payout, default));
        Assert.Equal(0, handler.PayoutPosts);
    }

    [Fact]
    public async Task CannotSendSandboxRecordInLiveEnvironment()
    {
        var handler = new FakeHandler(_ => throw new Exception("Must not call PayPal"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Service(handler, "Live").SendPayoutAsync(Payout(), default));
        Assert.Equal(0, handler.PayoutPosts);
    }

    private static SellerPayout Payout() => new() { Id = Guid.NewGuid(), RecipientEmail = "seller@example.com",
        JodAmount = 70m, Amount = 98m, Currency = "USD", Environment = "Sandbox", BatchId = "batch-1" };
    private static PayPalPaymentService Service(FakeHandler handler, string environment = "Sandbox") => new(new HttpClient(handler),
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> {
            ["PayPal:ClientId"] = "unit-client", ["PayPal:ClientSecret"] = "unit-secret",
            ["PayPal:PayoutsEnabled"] = "true", ["PayPal:Environment"] = environment }).Build());
    private sealed class FakeHandler(Func<HttpRequestMessage,string> response) : HttpMessageHandler
    {
        public int PayoutPosts { get; private set; }
        public string? PayoutBody { get; private set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.Method == HttpMethod.Post && request.RequestUri!.AbsolutePath.EndsWith("/payouts"))
            { PayoutPosts++; PayoutBody = await request.Content!.ReadAsStringAsync(ct); }
            return new(HttpStatusCode.OK) { Content = new StringContent(response(request), Encoding.UTF8, "application/json") };
        }
    }
}
