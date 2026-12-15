using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace StockMind.Security;

// Local Visual Studio setup only. Deployed environments use configured secrets.
internal static class LocalGoogleClient
{
    private static string FileName => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StockMind", "google-client.protected");

    private static readonly Lazy<IDataProtector> ClientProtector = new(() =>
    {
        var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "StockMind", "GoogleDataProtectionKeys");
        var provider = DataProtectionProvider.Create(new DirectoryInfo(directory), options =>
        {
            options.SetApplicationName("StockMind.LocalGoogle");
            if (OperatingSystem.IsWindows()) options.ProtectKeysWithDpapi();
        });
        return provider.CreateProtector("StockMind.Google.WebClient.v1");
    });

    private static IDataProtector Protector() => ClientProtector.Value;

    internal static bool CanImport(HttpContext context, IWebHostEnvironment environment, IConfiguration configuration) =>
        environment.IsDevelopment()
        && context.Connection.RemoteIpAddress is { } remote && IPAddress.IsLoopback(remote)
        && Uri.TryCreate($"{context.Request.Scheme}://{context.Request.Host}", UriKind.Absolute, out var uri)
        && uri.IsLoopback
        && (!GoogleAuthentication.IsConfigured(configuration) || configuration["Authentication:Google:LocalImport"] == "true");

    internal static string Callback(HttpRequest request) =>
        $"{request.Scheme}://{request.Host}{request.PathBase}/signin-google";

    internal static void Load(ConfigurationManager configuration)
    {
        if (!File.Exists(FileName) || GoogleAuthentication.IsConfigured(configuration)) return;
        try
        {
            var client = JsonSerializer.Deserialize<Client>(Protector().Unprotect(File.ReadAllText(FileName)));
            if (client is null) return;
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Authentication:Google:ClientId"] = client.Id,
                ["Authentication:Google:ClientSecret"] = client.Secret,
                ["Authentication:Google:LocalImport"] = "true"
            });
        }
        catch (Exception ex) when (ex is CryptographicException or IOException or UnauthorizedAccessException or JsonException)
        {
            Console.Error.WriteLine("The local Google settings could not be opened. Import the web client again from Admin Settings.");
        }
    }

    internal static async Task<string?> ImportAsync(IFormFile? file, string callback, CancellationToken ct)
    {
        const string invalid = "Choose the original JSON file for a Google Web application client.";
        if (file is not { Length: > 0 and <= 32768 }) return invalid;
        try
        {
            await using var input = file.OpenReadStream();
            using var json = await JsonDocument.ParseAsync(input, cancellationToken: ct);
            if (json.RootElement.ValueKind != JsonValueKind.Object ||
                !json.RootElement.TryGetProperty("web", out var web) || web.ValueKind != JsonValueKind.Object ||
                !web.TryGetProperty("client_id", out var id) || id.ValueKind != JsonValueKind.String ||
                !web.TryGetProperty("client_secret", out var secret) || secret.ValueKind != JsonValueKind.String ||
                id.GetString() is not { Length: > 27 and <= 512 } clientId ||
                !clientId.EndsWith(".apps.googleusercontent.com", StringComparison.Ordinal) ||
                secret.GetString() is not { Length: > 0 and <= 512 } clientSecret || string.IsNullOrWhiteSpace(clientSecret))
                return invalid;

            if (!web.TryGetProperty("redirect_uris", out var redirects) || redirects.ValueKind != JsonValueKind.Array ||
                !redirects.EnumerateArray().Any(item => item.ValueKind == JsonValueKind.String && item.GetString() == callback))
                return "Add the exact redirect URI shown here in Google Cloud and download the JSON file again.";

            var encrypted = Protector().Protect(JsonSerializer.Serialize(new Client(clientId, clientSecret)));
            Directory.CreateDirectory(Path.GetDirectoryName(FileName)!);
            var temp = FileName + "." + Guid.NewGuid().ToString("N");
            try
            {
                await File.WriteAllTextAsync(temp, encrypted, ct);
                File.Move(temp, FileName, overwrite: true);
            }
            finally { File.Delete(temp); }
            return null;
        }
        catch (JsonException) { return invalid; }
        catch (Exception ex) when (ex is CryptographicException or IOException or UnauthorizedAccessException)
        {
            return "Stock Mind could not save the Google configuration on this computer.";
        }
    }

    private sealed record Client(string Id, string Secret);
}
