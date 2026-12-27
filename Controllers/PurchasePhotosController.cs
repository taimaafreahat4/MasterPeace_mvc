using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using StockMind.Data;
using StockMind.Services;

namespace StockMind.Controllers;

[Authorize(Roles = "seller")]
public sealed class PurchasePhotosController(StockMindDb db, ProductPhotoEnhancer enhancer, ProductPhotoFocus photoFocus,
    ILogger<PurchasePhotosController> logger) : StockController
{
    [HttpPost("/Purchase/EnhancePhoto"), HttpPost("/Seller/EnhancePhoto"), EnableRateLimiting("product-photo")]
    [RequestSizeLimit(1_700_000)]
    public async Task<IActionResult> Enhance(IFormFile? photo, string background = "white", bool improveLighting = true,
        bool automaticFocus = false, string? productName = null,
        CancellationToken cancellationToken = default)
    {
        Response.Headers.CacheControl = "no-store";
        if (!ModelState.IsValid || background is not ("white" or "transparent")) return BadRequest(new { error = "photoInvalid" });
        if (!await db.SellerProfiles.AsNoTracking().AnyAsync(seller => seller.UserId == UserId, cancellationToken))
            return Forbid();
        var (bytes, mime) = await SellerAnalysisPhoto.ReadAsync(photo, cancellationToken);
        if (bytes is null || mime is null) return BadRequest(new { error = "photoInvalid" });
        if (!ProductPhotoEnhancer.HasSafeDimensions(bytes)) return UnprocessableEntity(new { error = "photoUnclear" });
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(150));
        try
        {
            var focus = automaticFocus ? await photoFocus.FindAsync(bytes, mime, productName ?? "", deadline.Token) : null;
            var result = await enhancer.EnhanceAsync(bytes, background == "transparent", improveLighting, deadline.Token, focus);
            Response.Headers["X-Product-Framing"] = automaticFocus ? focus is null ? "manual-recommended" : "automatic" : "manual";
            Response.Headers.XContentTypeOptions = "nosniff";
            return File(result, background == "transparent" ? "image/webp" : "image/jpeg");
        }
        catch (ArgumentException)
        {
            return UnprocessableEntity(new { error = "photoUnclear" });
        }
        catch (PhotoEnhancementBusyException)
        {
            return StatusCode(429, new { error = "photoBusy" });
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return StatusCode(504, new { error = "photoTimeout" });
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidDataException
            or Microsoft.ML.OnnxRuntime.OnnxRuntimeException)
        {
            if (deadline.IsCancellationRequested)
                return StatusCode(504, new { error = "photoTimeout" });
            logger.LogWarning("Product photo enhancement unavailable ({FailureType}).", exception.GetType().Name);
            return StatusCode(503, new { error = "photoUnavailable" });
        }
    }
}
