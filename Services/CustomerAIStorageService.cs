using Microsoft.AspNetCore.Http;
using StockMind.Models;

namespace StockMind.Services;

public sealed record StoredCustomerImage(string StorageKey, string MimeType, long FileSize, byte[] Bytes);

public sealed class CustomerAIStorageService(IWebHostEnvironment environment, IConfiguration configuration)
{
    private static readonly IReadOnlyDictionary<string, string> MimeByExtension = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg", [".png"] = "image/png", [".webp"] = "image/webp"
    };

    public async Task<StoredCustomerImage> ReadUploadAsync(IFormFile file, CancellationToken cancellationToken)
    {
        var limit = Math.Clamp(configuration.GetValue<int?>("CustomerAI:Security:MaxUploadSizeMb") ?? 10, 1, 20) * 1024L * 1024L;
        if (file.Length <= 0 || file.Length > limit) throw new InvalidOperationException($"Image size must be between one byte and {limit / 1024 / 1024} MB.");
        await using var input = file.OpenReadStream();
        using var memory = new MemoryStream();
        await input.CopyToAsync(memory, cancellationToken);
        var bytes = memory.ToArray();
        var mime = DetectMime(bytes);
        if (mime is null) throw new InvalidOperationException("Only valid JPG, PNG or WEBP images are supported.");
        return new StoredCustomerImage("", mime, bytes.LongLength, bytes);
    }

    public Task<StoredCustomerImage> SaveUploadAsync(StoredCustomerImage image, CancellationToken cancellationToken)
        => SaveAsync(image.Bytes, image.MimeType, cancellationToken);

    public async Task<StoredCustomerImage> SaveGeneratedAsync(byte[] bytes, CancellationToken cancellationToken)
        => await SaveAsync(bytes, "image/jpeg", cancellationToken);

    public string PathFor(string storageKey) => Path.Combine(Root, storageKey.Replace('/', Path.DirectorySeparatorChar));

    public async Task<StoredCustomerImage?> ReadUploadAsync(string storageKey, CancellationToken cancellationToken)
    {
        var path = PathFor(storageKey);
        if (!File.Exists(path)) return null;
        try
        {
            var bytes = await File.ReadAllBytesAsync(path, cancellationToken);
            return DetectMime(bytes) is { } mime ? new StoredCustomerImage(storageKey, mime, bytes.LongLength, bytes) : null;
        }
        catch (IOException) { return null; }
    }

    private async Task<StoredCustomerImage> SaveAsync(byte[] bytes, string mime, CancellationToken cancellationToken)
    {
        var extension = mime switch { "image/png" => ".png", "image/webp" => ".webp", _ => ".jpg" };
        var key = $"{DateTime.UtcNow:yyyy/MM}/{Guid.NewGuid():N}{extension}";
        var path = PathFor(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path, bytes, cancellationToken);
        return new StoredCustomerImage(key.Replace('\\', '/'), mime, bytes.LongLength, bytes);
    }

    private string Root => Path.Combine(environment.ContentRootPath, "App_Data", "customer-ai");

    internal static string? DetectMime(byte[] bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF) return "image/jpeg";
        if (bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47
            && bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A) return "image/png";
        if (bytes.Length >= 12 && System.Text.Encoding.ASCII.GetString(bytes, 0, 4) == "RIFF"
            && System.Text.Encoding.ASCII.GetString(bytes, 8, 4) == "WEBP") return "image/webp";
        return null;
    }
}
