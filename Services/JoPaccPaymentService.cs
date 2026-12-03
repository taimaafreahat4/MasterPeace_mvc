using System.Net.Http.Json;
using System.Text.Json;

namespace StockMind.Services;

/// <summary>
/// Adapter for the JoPACC PIS sample supplied with the project. It is limited
/// to the sample Sandbox flow; production acceptance needs a merchant-acquirer
/// contract and verified settlement notifications.
/// </summary>
public sealed class JoPaccPaymentService(
    HttpClient client,
    IConfiguration configuration,
    IWebHostEnvironment environment)
{
    public bool SandboxEnabled => environment.IsDevelopment()
        && configuration.GetValue<bool>("JoPacc:Enabled")
        && string.Equals(configuration["JoPacc:Environment"], "Sandbox", StringComparison.OrdinalIgnoreCase);

    public async Task<JoPaccInitiation> InitiateAsync(
        decimal amount,
        int durationMonths,
        Guid checkoutId,
        CancellationToken cancellationToken = default)
    {
        EnsureSandboxEnabled();
        if (amount <= 0 || checkoutId == Guid.Empty)
            throw new ArgumentException("A valid amount and checkout reference are required.");

        using var request = new HttpRequestMessage(HttpMethod.Post, RequiredPath("JoPacc:InitiationPath"));
        request.Headers.Add("x-interactions-id", Guid.NewGuid().ToString("D"));
        request.Headers.Add("x-idempotency-key", checkoutId.ToString("N"));
        request.Content = JsonContent.Create(new
        {
            groupHeader = new
            {
                batchBooking = "true",
                numberOfTrx = "1",
                paymentMethod = "DOMESTIC.CLIQ",
                totalTrxAmount = new { amount, currency = "JOD" },
                batchPurpose = "PIS.IPS.Initiation.ecom"
            },
            instructionsInfo = new[]
            {
                new
                {
                    trxAmount = new { amount, currency = "JOD" },
                    identifications = new { endToEnd = "SM-" + checkoutId.ToString("N") },
                    remittanceInformation = new
                    {
                        unstructured = new[] { $"Stock Mind Premium, {durationMonths} month(s)" }
                    }
                }
            }
        });

        using var response = await SendAsync(request, cancellationToken);
        using var document = await JsonDocument.ParseAsync(
            await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        var root = document.RootElement;
        var messageId = ReadString(root, "messageId");
        if (string.IsNullOrWhiteSpace(messageId))
            throw new HttpRequestException("JoPACC Sandbox response did not include a message ID.");

        string? instructionId = null;
        if (root.TryGetProperty("instructionsInfo", out var instructions)
            && instructions.ValueKind == JsonValueKind.Array
            && instructions.GetArrayLength() > 0)
            instructionId = ReadString(instructions[0], "instructionId");

        return new JoPaccInitiation(messageId, instructionId, ReadString(root, "totalResult"));
    }

    public async Task<string> GetStatusAsync(string messageId, CancellationToken cancellationToken = default)
    {
        EnsureSandboxEnabled();
        if (string.IsNullOrWhiteSpace(messageId))
            throw new ArgumentException("A message ID is required.", nameof(messageId));

        var path = RequiredPath("JoPacc:InitiationPath").TrimEnd('/') + "/" + Uri.EscapeDataString(messageId);
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("x-interactions-id", Guid.NewGuid().ToString("D"));
        using var response = await SendAsync(request, cancellationToken);
        using var document = await JsonDocument.ParseAsync(
            await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);

        return ReadString(document.RootElement, "totalResult")
            ?? ReadString(document.RootElement, "transactionStatus")
            ?? ReadString(document.RootElement, "status")
            ?? "Unknown";
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        try
        {
            var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (response.IsSuccessStatusCode) return response;
            response.Dispose();
            throw new HttpRequestException("JoPACC Sandbox request failed.");
        }
        catch (HttpRequestException)
        {
            throw new HttpRequestException("JoPACC Sandbox is unavailable. No payment was confirmed.");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new HttpRequestException("JoPACC Sandbox timed out. No payment was confirmed.");
        }
    }

    private void EnsureSandboxEnabled()
    {
        if (!SandboxEnabled)
            throw new InvalidOperationException("JoPACC Sandbox is not enabled for this environment.");
    }

    private string RequiredPath(string key) => configuration[key]
        ?? throw new InvalidOperationException($"Missing JoPACC setting: {key}");

    private static string? ReadString(JsonElement element, string propertyName)
    {
        if (!element.TryGetProperty(propertyName, out var value)) return null;
        return value.ValueKind == JsonValueKind.String ? value.GetString() : value.ToString();
    }
}

public sealed record JoPaccInitiation(string MessageId, string? InstructionId, string? Status);
