using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using SkiaSharp;
using StockMind.Models;

namespace StockMind.Services;
public sealed class DeliveryCryptography(IConfiguration configuration, IDataProtectionProvider protection)
{
    private readonly IDataProtector protector = protection.CreateProtector("StockMind.Delivery.Signature.v1");
    public bool Ready => !string.IsNullOrWhiteSpace(configuration["DeliverySignature:PrivateKey"])
        && !string.IsNullOrWhiteSpace(configuration["DeliverySignature:OtpPepper"])
        && !string.IsNullOrWhiteSpace(configuration["DeliverySignature:KeyId"]);
    public string KeyId => configuration["DeliverySignature:KeyId"] ?? throw new InvalidOperationException("Delivery signing is not configured.");
    public static string RandomId() => Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
    public static string HashText(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    public byte[] OtpHash(string code, byte[] salt, long receiptId, long userId)
    {
        var key = Convert.FromBase64String(configuration["DeliverySignature:OtpPepper"] ?? "");
        if (key.Length < 32) throw new InvalidOperationException("Delivery OTP pepper is not configured.");
        return HMACSHA256.HashData(key, Encoding.UTF8.GetBytes($"{receiptId}:{userId}:{Convert.ToHexString(salt)}:{code}"));
    }
    public static bool OtpUsable(DeliveryOtp otp, DateTime now) =>
        otp.ConsumedAtUtc is null && otp.ExpiresAtUtc > now && otp.Attempts < otp.MaxAttempts;
    public bool OtpMatches(DeliveryOtp otp, string code, DateTime now) => OtpUsable(otp, now)
        && CryptographicOperations.FixedTimeEquals(otp.CodeHash, OtpHash(code, otp.Salt, otp.ReceiptId, otp.UserId));
    public static string Canonical(DeliveryDocument document) => JsonSerializer.Serialize(document);
    public static byte[] EvidenceHash(string document, byte[] signature)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes(document)); hash.AppendData(new byte[] {0}); hash.AppendData(signature);
        return hash.GetHashAndReset();
    }
    public string SignHash(byte[] hash)
    {
        using var key = ECDsa.Create();
        key.ImportPkcs8PrivateKey(Convert.FromBase64String(configuration["DeliverySignature:PrivateKey"] ?? ""), out _);
        if (key.KeySize != 256) throw new InvalidOperationException("Use an ECDSA P-256 signing key.");
        return Convert.ToBase64String(key.SignHash(hash));
    }
    public bool Verify(DeliveryReceipt receipt)
    {
        try {
            if (receipt.Status != "Signed" || receipt.SignatureImage is null || receipt.DocumentJson is null) return false;
            var image = Decrypt(receipt.SignatureImage);
            var hash = EvidenceHash(receipt.DocumentJson, image);
            if (!CryptographicOperations.FixedTimeEquals(hash, Convert.FromHexString(receipt.DocumentHash!))) return false;
            var document = JsonSerializer.Deserialize<DeliveryDocument>(receipt.DocumentJson);
            if (document is null || document.ReceiptId != receipt.Id || document.OrderId != receipt.OrderId
                || document.BuyerId != receipt.BuyerId || document.SignedAtUtc != receipt.SignedAtUtc
                || document.Nonce != receipt.VerificationCode || document.Ip != receipt.IpAddress
                || document.UserAgent != receipt.UserAgent || document.Latitude != receipt.GeoLat || document.Longitude != receipt.GeoLng
                || receipt.SellerId != (document.SellerIds.Length==1 ? (long?)document.SellerIds[0] : null)) return false;
            using var key = ECDsa.Create();
            if (receipt.SigningKeyId == KeyId)
                key.ImportPkcs8PrivateKey(Convert.FromBase64String(configuration["DeliverySignature:PrivateKey"]!), out _);
            else
                key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(configuration[$"DeliverySignature:PublicKeys:{receipt.SigningKeyId}"] ?? ""), out _);
            return key.VerifyHash(hash, Convert.FromBase64String(receipt.ServerSignature!));
        } catch (Exception ex) when (ex is CryptographicException or FormatException or ArgumentException or JsonException or InvalidOperationException) { return false; }
    }
    public byte[] Encrypt(byte[] bytes) => protector.Protect(bytes);
    public byte[] Decrypt(byte[] bytes) => protector.Unprotect(bytes);
    public static byte[] CleanPng(string value)
    {
        const string prefix = "data:image/png;base64,";
        if (!value.StartsWith(prefix, StringComparison.Ordinal) || value.Length > 280000) throw new ArgumentException("Invalid signature image.");
        byte[] bytes;
        try { bytes = Convert.FromBase64String(value[prefix.Length..]); } catch (FormatException) { throw new ArgumentException("Invalid signature image."); }
        if (bytes.Length > 204800 || bytes.Length < 40 || !bytes.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}))
            throw new ArgumentException("Invalid signature image.");
        using var stream = new SKMemoryStream(bytes);
        using var codec = SKCodec.Create(stream);
        if (codec is null || codec.Info.Width is < 100 or > 2048 || codec.Info.Height is < 40 or > 1024)
            throw new ArgumentException("Invalid signature dimensions.");
        using var source = SKBitmap.Decode(bytes);
        if (source is null) throw new ArgumentException("Invalid signature image.");
        using var bitmap = new SKBitmap(source.Width, source.Height);
        using (var canvas = new SKCanvas(bitmap)) { canvas.Clear(SKColors.White); canvas.DrawBitmap(source, 0, 0); }
        if (bitmap.Pixels.Count(p => p.Red < 220 && p.Green < 220 && p.Blue < 220) < 30)
            throw new ArgumentException("Draw a signature first.");
        using var image = SKImage.FromBitmap(bitmap);
        using var encoded = image.Encode(SKEncodedImageFormat.Png,100);
        var result = encoded.ToArray();
        if (result.Length > 204800) throw new ArgumentException("Signature image is too large.");
        return result;
    }
}
