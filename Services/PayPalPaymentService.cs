using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace StockMind.Services;

/// <summary>
/// Server-side adapter for PayPal Orders v2. Client credentials are read from
/// configuration and are never sent to the browser. The browser only receives
/// the public client id needed by the PayPal JS SDK.
/// </summary>
public sealed partial class PayPalPaymentService(HttpClient client, IConfiguration configuration)
{
    private const string SandboxBaseUrl = "https://api-m.sandbox.paypal.com/";
    private const string LiveBaseUrl = "https://api-m.paypal.com/";

    public string ClientId => configuration["PayPal:ClientId"]?.Trim() ?? "";

    private string ClientSecret => configuration["PayPal:ClientSecret"]?.Trim() ?? "";

    public string Environment => string.Equals(configuration["PayPal:Environment"], "Live",
        StringComparison.OrdinalIgnoreCase) ? "Live" : "Sandbox";

    public string Currency => (configuration["PayPal:Currency"]?.Trim() ?? "USD").ToUpperInvariant();

    public bool IsConfigured => !LooksLikePlaceholder(ClientId)
        && !LooksLikePlaceholder(ClientSecret);

    public decimal ConvertFromPlanCurrency(decimal amount, string planCurrency)
    {
        if (amount <= 0) throw new ArgumentException("A positive amount is required.", nameof(amount));
        if (string.Equals(planCurrency, Currency, StringComparison.OrdinalIgnoreCase))
            return decimal.Round(amount, 2, MidpointRounding.AwayFromZero);

        var key = $"PayPal:{planCurrency.Trim().ToUpperInvariant()}To{Currency}Rate";
        var rate = configuration.GetValue<decimal?>(key);
        if (rate is null or <= 0)
            throw new InvalidOperationException($"Missing PayPal exchange rate setting: {key}.");
        return decimal.Round(amount * rate.Value, 2, MidpointRounding.AwayFromZero);
    }

    public async Task<string> CreateOrderAsync(
        Guid checkoutId,
        decimal amount,
        string currency,
        string description,
        CancellationToken cancellationToken = default)
    {
        EnsureConfigured();
        if (checkoutId == Guid.Empty || amount <= 0) throw new ArgumentException("A valid checkout and amount are required.");
        if (string.IsNullOrWhiteSpace(currency) || currency.Length != 3)
            throw new ArgumentException("A valid ISO currency code is required.", nameof(currency));

        var token = await GetAccessTokenAsync(cancellationToken);
        using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint("v2/checkout/orders"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Add("PayPal-Request-Id", "stockmind-" + checkoutId.ToString("N"));
        request.Headers.Add("Prefer", "return=representation");
        request.Content = JsonContent(new
        {
            intent = "CAPTURE",
            purchase_units = new[]
            {
                new
                {
                    reference_id = checkoutId.ToString("N"),
                    custom_id = checkoutId.ToString("N"),
                    description = description.Trim()[..Math.Min(description.Trim().Length, 127)],
                    amount = new
                    {
                        currency_code = currency.ToUpperInvariant(),
                        value = amount.ToString("0.00", CultureInfo.InvariantCulture)
                    }
                }
            }
        });

        using var response = await SendAsync(request, cancellationToken);
        using var document = await JsonDocument.ParseAsync(
            await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        var orderId = ReadString(document.RootElement, "id");
        if (string.IsNullOrWhiteSpace(orderId))
            throw new HttpRequestException("PayPal did not return an order id.");
        return orderId;
    }

    public Task<PayPalCaptureResult> CaptureOrderAsync(
        string orderId, CancellationToken cancellationToken = default)
        => CaptureOrderAsync(orderId, Guid.Empty, cancellationToken);

    public async Task<PayPalCaptureResult> CaptureOrderAsync(
        string orderId,
        Guid requestId,
        CancellationToken cancellationToken = default)
    {
        EnsureConfigured();
        if (string.IsNullOrWhiteSpace(orderId)) throw new ArgumentException("A PayPal order id is required.", nameof(orderId));

        var token = await GetAccessTokenAsync(cancellationToken);
        using var request = new HttpRequestMessage(HttpMethod.Post,
            Endpoint("v2/checkout/orders/" + Uri.EscapeDataString(orderId) + "/capture"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (requestId != Guid.Empty)
            request.Headers.Add("PayPal-Request-Id", "stockmind-capture-" + requestId.ToString("N"));
        request.Headers.Add("Prefer", "return=representation");
        request.Content = JsonContent(new { });

        using var response = await SendAsync(request, cancellationToken);
        using var document = await JsonDocument.ParseAsync(
            await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        var root = document.RootElement;
        var status = ReadString(root, "status") ?? "";
        var captureId = "";
        decimal? amount = null;
        string? currency = null;

        if (root.TryGetProperty("purchase_units", out var units)
            && units.ValueKind == JsonValueKind.Array && units.GetArrayLength() > 0)
        {
            var unit = units[0];
            if (unit.TryGetProperty("payments", out var payments)
                && payments.TryGetProperty("captures", out var captures)
                && captures.ValueKind == JsonValueKind.Array && captures.GetArrayLength() > 0)
            {
                var capture = captures[0];
                captureId = ReadString(capture, "id") ?? "";
                if (capture.TryGetProperty("amount", out var captureAmount))
                {
                    currency = ReadString(captureAmount, "currency_code");
                    var rawAmount = captureAmount.TryGetProperty("value", out var value)
                        ? value.ValueKind == JsonValueKind.String ? value.GetString() : value.ToString()
                        : null;
                    if (decimal.TryParse(rawAmount, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed))
                        amount = parsed;
                }
            }
        }

        return new PayPalCaptureResult(status, captureId, amount, currency);
    }

    private async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint("v1/oauth2/token"));
        var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes(ClientId + ":" + ClientSecret));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", basic);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials"
        });

        using var response = await SendAsync(request, cancellationToken);
        using var document = await JsonDocument.ParseAsync(
            await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        var token = ReadString(document.RootElement, "access_token");
        if (string.IsNullOrWhiteSpace(token))
            throw new HttpRequestException("PayPal did not return an access token.");
        return token;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        try
        {
            var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (response.IsSuccessStatusCode) return response;
            response.Dispose();
            throw new HttpRequestException("PayPal rejected the payment request.");
        }
        catch (HttpRequestException)
        {
            throw;
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new HttpRequestException("PayPal timed out. No payment was confirmed.");
        }
    }

    private Uri Endpoint(string path) => new Uri(
        new Uri(string.Equals(Environment, "Live", StringComparison.OrdinalIgnoreCase) ? LiveBaseUrl : SandboxBaseUrl),
        path);

    private void EnsureConfigured()
    {
        if (!IsConfigured)
            throw new InvalidOperationException("PayPal is not configured. Add PayPal client credentials to server configuration.");
    }

    private static bool LooksLikePlaceholder(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return true;
        var normalized = value.Trim().ToLowerInvariant();
        return normalized.Contains("your")
            || normalized.Contains("example")
            || normalized.Contains("placeholder")
            || normalized.Contains("replace")
            || normalized.Contains("changeme");
    }

    private static StringContent JsonContent(object value) => new(
        JsonSerializer.Serialize(value), Encoding.UTF8, "application/json");

    private static string? ReadString(JsonElement element, string propertyName)
    {
        if (!element.TryGetProperty(propertyName, out var value)) return null;
        return value.ValueKind == JsonValueKind.String ? value.GetString() : value.ToString();
    }
}

public sealed record PayPalCaptureResult(string Status, string CaptureId, decimal? Amount, string? Currency);
