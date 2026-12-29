using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using StockMind.Models.Database;

namespace StockMind.Services;

public sealed partial class PayPalPaymentService
{
    public bool PayoutsEnabled => IsConfigured && (configuration.GetValue<bool>("PayPal:PayoutsEnabled")
        || Environment == "Sandbox" && configuration.GetValue<bool>("PayPal:SandboxPayoutsEnabled"));

    public string? SandboxRecipientEmail
    {
        get
        {
            if (Environment != "Sandbox") return null;
            var email = configuration["PayPal:SandboxRecipientEmail"]?.Trim();
            return email is not null && System.Net.Mail.MailAddress.TryCreate(email, out var address)
                && address.Address == email ? email : null;
        }
    }

    public async Task VerifySandboxAsync(CancellationToken ct)
    {
        if (Environment != "Sandbox" || !PayoutsEnabled) throw new InvalidOperationException();
        await GetAccessTokenAsync(ct);
    }

    public async Task<PayPalPayoutResult> DailyCheckoutStatusAsync(SellerPayout p, CancellationToken ct)
    {
        if (Environment != "Sandbox" || p.Environment != "Sandbox" || p.TestDay == null
            || p.BatchId?.StartsWith("order:", StringComparison.Ordinal) != true)
            throw new InvalidOperationException();
        var id = p.BatchId[6..];
        using var request = new HttpRequestMessage(HttpMethod.Get, Endpoint("v2/checkout/orders/" + Uri.EscapeDataString(id)));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await GetAccessTokenAsync(ct));
        using var response = await SendAsync(request, ct);
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        var root = json.RootElement;
        var unit = root.GetProperty("purchase_units").EnumerateArray().Single();
        var capture = unit.GetProperty("payments").GetProperty("captures").EnumerateArray().Single();
        var amount = capture.GetProperty("amount");
        if (ReadString(root,"id") != id || ReadString(unit,"custom_id") != p.Id.ToString("N")
            || ReadString(amount,"currency_code") != p.Currency
            || ReadString(amount,"value") != p.Amount.ToString("0.00", CultureInfo.InvariantCulture))
            throw new InvalidOperationException("Checkout mismatch.");
        var state = ReadString(capture,"status");
        var item = ReadString(capture,"id");
        return new(state == "COMPLETED" && !string.IsNullOrEmpty(item) ? "SUCCESS"
            : state == "PENDING" ? "PENDING" : "Unknown", item ?? "");
    }

    public async Task<string> SendPayoutAsync(SellerPayout payout, CancellationToken ct)
    {
        EnsureConfigured();
        if (payout.RecipientEmail.Trim().EndsWith(".invalid", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Demo-only email addresses cannot receive PayPal payouts.");
        if (payout.TestDay != null && (payout.Environment != "Sandbox" || Environment != "Sandbox"))
            throw new InvalidOperationException("Daily test transfers cannot use Live PayPal.");
        if (!PayoutsEnabled || payout.Environment != Environment || payout.Amount <= 0)
            throw new InvalidOperationException("PayPal Payouts is unavailable for this transfer.");
        using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint("v1/payments/payouts"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await GetAccessTokenAsync(ct));
        request.Headers.Add("PayPal-Request-Id", payout.Id.ToString("N"));
        request.Content = JsonContent(new {
            sender_batch_header = new { sender_batch_id = "sm-" + payout.Id.ToString("N"),
                email_subject = payout.TestDay.HasValue ? "StockMind daily Sandbox test" : "Your StockMind monthly earnings" },
            items = new[] { new { recipient_type = "EMAIL", receiver = payout.RecipientEmail,
                sender_item_id = payout.Id.ToString("N"),
                amount = new { value = payout.Amount.ToString("0.00", CultureInfo.InvariantCulture), currency = payout.Currency },
                note = payout.TestDay.HasValue ? "Daily Sandbox test · seller share 70%" : "StockMind seller earnings: 70% of eligible monthly product sales." } }
        });
        using var response = await SendAsync(request, ct);
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        return json.RootElement.GetProperty("batch_header").GetProperty("payout_batch_id").GetString()
            ?? throw new HttpRequestException("PayPal did not return a payout reference.");
    }

    public async Task<PayPalPayoutResult> CheckPayoutAsync(SellerPayout payout, CancellationToken ct)
    {
        EnsureConfigured();
        if (payout.Environment != Environment || string.IsNullOrWhiteSpace(payout.BatchId))
            throw new InvalidOperationException("Check the original PayPal environment and payout reference.");
        using var request = new HttpRequestMessage(HttpMethod.Get,
            Endpoint("v1/payments/payouts/" + Uri.EscapeDataString(payout.BatchId) + "?page_size=10"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await GetAccessTokenAsync(ct));
        using var response = await SendAsync(request, ct);
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        var root = json.RootElement;
        if (root.GetProperty("batch_header").GetProperty("payout_batch_id").GetString() != payout.BatchId)
            throw new InvalidOperationException("Payout reference mismatch.");
        var items = root.GetProperty("items");
        if (items.GetArrayLength() != 1) throw new InvalidOperationException("Payout requires review.");
        var item = items[0];
        var detail = item.GetProperty("payout_item");
        var amount = detail.GetProperty("amount");
        if (detail.GetProperty("sender_item_id").GetString() != payout.Id.ToString("N")
            || !string.Equals(detail.GetProperty("receiver").GetString(), payout.RecipientEmail, StringComparison.OrdinalIgnoreCase)
            || amount.GetProperty("currency").GetString() != payout.Currency
            || decimal.Parse(amount.GetProperty("value").GetString()!, CultureInfo.InvariantCulture) != payout.Amount)
            throw new InvalidOperationException("Payout recipient or amount mismatch. Review required.");
        return new(item.GetProperty("transaction_status").GetString() ?? "PENDING",
            item.GetProperty("payout_item_id").GetString() ?? "");
    }
}

public sealed record PayPalPayoutResult(string Status, string ItemId);
