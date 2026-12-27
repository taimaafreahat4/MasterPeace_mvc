using SkiaSharp;
using StockMind.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace StockMind.Services;

public static class SellerVerificationUploads
{
    public const int MaxFileBytes = 5 * 1024 * 1024;

    public static async Task<List<SellerVerificationDocument>> ValidateAsync(SellerVerificationForm form,
        ModelStateDictionary state, string prefix, CancellationToken ct)
    {
        string Key(string field) => string.IsNullOrEmpty(prefix) ? field : prefix + "." + field;
        if (!form.Declaration) state.AddModelError(Key(nameof(form.Declaration)), "Confirm that the details and documents are accurate and you are authorized to represent this business.");
        var documents = new List<SellerVerificationDocument>();
        var files = new (string Field, string Kind, IFormFile? File, bool Required)[]
        {
            (nameof(form.Registration), "registration", form.Registration, true),
            (nameof(form.Identity), "identity", form.Identity, true),
            (nameof(form.Authorization), "authorization", form.Authorization, form.ApplicantCapacity == "representative"),
            (nameof(form.ActivityLicense), "license", form.ActivityLicense, form.RequiresActivityLicense),
            (nameof(form.GoodsInvoice), "invoice", form.GoodsInvoice, false)
        };
        foreach (var entry in files)
        {
            try
            {
                var document = await ReadAsync(entry.File, entry.Kind, ct);
                if (document is not null) documents.Add(document);
                else if (entry.Required) state.AddModelError(Key(entry.Field), $"Upload your {SellerVerificationLabels.Document(entry.Kind).ToLowerInvariant()}.");
            }
            catch (InvalidDataException ex) { state.AddModelError(Key(entry.Field), ex.Message); }
        }
        return documents;
    }

    public static SellerVerificationRequest Request(SellerVerificationForm form, List<SellerVerificationDocument> documents)
        => new()
        {
            LegalBusinessName = form.LegalBusinessName.Trim(), RegistrationNumber = form.RegistrationNumber.Trim(),
            BusinessAddress = form.BusinessAddress.Trim(), ApplicantCapacity = form.ApplicantCapacity,
            RequiresActivityLicense = form.RequiresActivityLicense, Documents = documents
        };

    public static async Task<SellerVerificationDocument?> ReadAsync(IFormFile? file, string kind, CancellationToken ct)
    {
        if (file is null || file.Length == 0) return null;
        if (file.Length > MaxFileBytes) throw new InvalidDataException("Each document must be 5 MB or smaller.");
        await using var input = file.OpenReadStream();
        using var output = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await input.ReadAsync(buffer, ct)) > 0)
        {
            if (output.Length + read > MaxFileBytes) throw new InvalidDataException("Each document must be 5 MB or smaller.");
            await output.WriteAsync(buffer.AsMemory(0, read), ct);
        }
        var bytes = output.ToArray();
        string type, extension;
        if (bytes.AsSpan().StartsWith("%PDF-"u8) && bytes.Length > 20
            && System.Text.Encoding.ASCII.GetString(bytes.AsSpan(Math.Max(0, bytes.Length - 1024))).Contains("%%EOF"))
        {
            // PDFs are always downloaded, never embedded or executed in the application.
            type = "application/pdf"; extension = "pdf";
        }
        else
        {
            using var data = SKData.CreateCopy(bytes);
            using var codec = SKCodec.Create(data);
            if (codec is null || codec.Info.Width <= 0 || codec.Info.Height <= 0
                || (long)codec.Info.Width * codec.Info.Height > 24_000_000
                || codec.EncodedFormat is not (SKEncodedImageFormat.Png or SKEncodedImageFormat.Jpeg))
                throw new InvalidDataException("Choose a readable PDF, JPG or PNG document, up to 5 MB.");
            using var bitmap = SKBitmap.Decode(codec);
            if (bitmap is null) throw new InvalidDataException("This image could not be read. Upload a clear JPG or PNG.");
            type = codec.EncodedFormat == SKEncodedImageFormat.Png ? "image/png" : "image/jpeg";
            extension = type == "image/png" ? "png" : "jpg";
        }
        return new SellerVerificationDocument
        {
            Kind = kind, FileName = $"{kind}.{extension}", ContentType = type, Content = bytes, Length = bytes.Length
        };
    }

    public static bool HasRequiredDocuments(SellerVerificationRequest request)
    {
        var kinds = request.Documents.Select(d => d.Kind).ToHashSet();
        return kinds.Contains("registration") && kinds.Contains("identity")
            && (request.ApplicantCapacity != "representative" || kinds.Contains("authorization"))
            && (!request.RequiresActivityLicense || kinds.Contains("license"));
    }
}
