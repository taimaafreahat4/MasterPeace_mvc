using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using StockMind.Models;

namespace StockMind.Services;

public sealed class CustomerChatClient(IHttpClientFactory clients, IOptions<CustomerAIOptions> options)
{
    private readonly CustomerAIGeminiOptions gemini = options.Value.Gemini;
    private readonly CustomerAINemotronOptions nemotron = options.Value.Nemotron;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { PropertyNameCaseInsensitive = true };
    private static readonly JsonSerializerOptions RequestJson = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private bool UseGemini => !string.IsNullOrWhiteSpace(gemini.ApiKey);
    public string Model => UseGemini ? gemini.Model : nemotron.Model;
    public bool IsConfigured => UseGemini || !string.IsNullOrWhiteSpace(nemotron.ApiKey);
    public bool VoiceConfigured => UseGemini;
    public bool CanCompareCatalogPhotos => UseGemini;

    public async Task<byte[]?> SpeakAsync(string text, CancellationToken cancellationToken)
    {
        if (!VoiceConfigured) return null;
        using var client = clients.CreateClient("customer-voice");
        using var request = new HttpRequestMessage(HttpMethod.Post, "interactions");
        request.Headers.Add("x-goog-api-key", gemini.ApiKey!.Trim());
        var style = CustomerAIService.RepliesInArabic(text)
            ? "Conversational Jordanian Arabic, warm and clear, with natural pauses."
            : "Friendly everyday English, at a clear and relaxed pace.";
        request.Content = JsonContent.Create(new
        {
            model = "gemini-3.8-flash-lite-tts",
            store = false,
            input = new[] { new { type = "user_input", content = new[]
            {
                new { type = "text", text, annotations = new[] { new { type = "speech_metadata", style } } }
            } } },
            response_format = new { type = "audio", mime_type = "audio/wav" },
            generation_config = new { speech_config = new[] { new { voice = "Kore" } } }
        });
        using var response = await client.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        if (!payload.TryGetProperty("steps", out var steps)) return null;
        foreach (var step in steps.EnumerateArray().Reverse())
        {
            if (!step.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array) continue;
            foreach (var part in content.EnumerateArray().Reverse())
            {
                if (part.TryGetProperty("type", out var type) && type.GetString() == "audio"
                    && part.TryGetProperty("data", out var data) && data.TryGetBytesFromBase64(out var bytes))
                    return bytes;
            }
        }
        return null;
    }

    public async Task<string> CompleteAsync(IReadOnlyList<object> messages, CancellationToken cancellationToken,
        JsonElement? responseSchema = null)
    {
        if (!IsConfigured) throw new InvalidOperationException("StockMind AI is temporarily unavailable.");
        var useGemini = UseGemini;
        var provider = useGemini ? "Gemini" : "Nemotron";
        var apiKey = useGemini ? gemini.ApiKey : nemotron.ApiKey;
        var timeout = useGemini ? gemini.TimeoutSeconds : nemotron.TimeoutSeconds;
        using var client = clients.CreateClient(useGemini ? "customer-gemini" : "customer-nemotron");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(timeout, 10, 300)));
        object? responseFormat = null;
        if (responseSchema.HasValue)
        {
            responseFormat = useGemini
                ? new
                {
                    type = "json_schema",
                    json_schema = new { name = "customer_catalog_result", strict = true, schema = responseSchema.Value }
                }
                : new { type = "json_object" };
        }

        var payload = new
        {
            model = Model,
            messages,
            stream = false,
            temperature = useGemini ? (decimal?)null : nemotron.Temperature,
            top_p = useGemini ? (double?)null : 0.95,
            max_tokens = Math.Clamp(useGemini ? gemini.MaxTokens : nemotron.MaxTokens, 100, 8192),
            reasoning_effort = useGemini ? "low" : "none",
            response_format = responseFormat
        };
        for (var attempt = 0; ; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "chat/completions");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey?.Trim());
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            request.Content = JsonContent.Create(payload, options: RequestJson);
            using var response = await client.SendAsync(request, deadline.Token);
            if (useGemini && attempt == 0 && response.StatusCode is HttpStatusCode.BadGateway
                or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(750), deadline.Token);
                continue;
            }
            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException($"{provider} request failed ({(int)response.StatusCode}).", null, response.StatusCode);
            var envelope = await response.Content.ReadFromJsonAsync<ChatEnvelope>(Json, deadline.Token);
            var content = envelope?.Choices?.FirstOrDefault()?.Message?.Content?.Trim();
            if (string.IsNullOrWhiteSpace(content)) throw new InvalidOperationException($"{provider} returned an empty response.");
            return content;
        }
    }

    private sealed class ChatEnvelope { public List<ChatChoice>? Choices { get; set; } }
    private sealed class ChatChoice { public ChatMessage? Message { get; set; } }
    private sealed class ChatMessage { public string? Content { get; set; } }
}

public sealed class FluxClient(IHttpClientFactory clients, IOptions<CustomerAIOptions> options)
{
    private readonly CustomerAIFluxOptions settings = options.Value.Flux;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { PropertyNameCaseInsensitive = true };
    public string Model => settings.Model;
    public bool IsConfigured => !string.IsNullOrWhiteSpace(settings.ApiKey);

    public async Task<byte[]> GenerateAsync(string prompt, CancellationToken cancellationToken)
    {
        if (!IsConfigured) throw new InvalidOperationException("Image generation is not configured. Add CustomerAI__Flux__ApiKey.");
        using var client = clients.CreateClient("customer-flux");
        client.Timeout = TimeSpan.FromSeconds(Math.Clamp(settings.TimeoutSeconds, 20, 300));
        using var request = new HttpRequestMessage(HttpMethod.Post, settings.Endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.ApiKey);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Content = JsonContent.Create(new { prompt = prompt.Trim()[..Math.Min(prompt.Trim().Length, 10000)], width = 1024, height = 1024, steps = 4, samples = 1 });
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException($"FLUX request failed ({(int)response.StatusCode}).");
        var envelope = JsonSerializer.Deserialize<FluxEnvelope>(body, Json);
        var base64 = envelope?.Artifacts?.FirstOrDefault()?.Base64;
        if (string.IsNullOrWhiteSpace(base64)) throw new InvalidOperationException("FLUX did not return an image.");
        return Convert.FromBase64String(base64);
    }

    private sealed class FluxEnvelope { public List<FluxArtifact>? Artifacts { get; set; } }
    private sealed class FluxArtifact { [JsonPropertyName("base64")] public string? Base64 { get; set; } }
}
