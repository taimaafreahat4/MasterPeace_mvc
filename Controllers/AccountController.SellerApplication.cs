using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using StockMind.Data;
using StockMind.Models;
using StockMind.Models.Database;
using StockMind.Security;
using StockMind.Services;

namespace StockMind.Controllers;

public sealed partial class AccountController
{
    [HttpGet, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> SellerApplication(CancellationToken ct)
        => await ApplicationPage(null, ct);

    [HttpGet, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> ApplicationStatus(CancellationToken ct)
    {
        var member = await ApplicationMember(ct);
        if (member?.SellerProfile is not { } profile) return Unauthorized();
        var latest = await db.SellerVerificationRequests.AsNoTracking().Where(r => r.SellerId == profile.SellerId)
            .OrderByDescending(r => r.Id).Select(r => new { r.Status, r.ReviewNotes }).FirstOrDefaultAsync(ct);
        return Json(new { status = profile.VerificationStatus == "approved" ? "approved" : latest?.Status ?? "needed" });
    }

    [HttpPost, EnableRateLimiting("account"), RequestSizeLimit(28_500_000)]
    [RequestFormLimits(MultipartBodyLengthLimit = 28_500_000)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> SubmitSellerApplication(SellerVerificationForm form, CancellationToken ct)
    {
        var member = await ApplicationMember(ct);
        if (member?.SellerProfile is not { } profile) return RedirectToAction(nameof(Login), new { role = "seller" });
        if (profile.VerificationStatus == "approved") return RedirectToAction(nameof(SellerApplication));
        var documents = await SellerVerificationUploads.ValidateAsync(form, ModelState, "", ct);
        if (!ModelState.IsValid) return await ApplicationPage(form, ct);
        await using var transaction = await Commerce.Lock(db);
        await db.Entry(profile).ReloadAsync(ct);
        var submitted = await db.SellerVerificationRequests.AnyAsync(r => r.SellerId == profile.SellerId && r.Status == "submitted", ct);
        if (profile.VerificationStatus == "approved" || submitted) return RedirectToAction(nameof(SellerApplication));
        var request = SellerVerificationUploads.Request(form, documents);
        request.SellerId = profile.SellerId;
        db.SellerVerificationRequests.Add(request);
        profile.VerificationStatus = "pending";
        db.AuditLogs.Add(new() { ActorUserId = member.UserId, EntityName = "SellerProfile", EntityId = profile.SellerId.ToString(),
            ActionName = "verification-submitted", CreatedAt = DateTime.UtcNow });
        await StockMind.Services.AdminNotifications.QueueAsync(db, "Seller application resubmitted",
            $"{member.FullName} ({member.Email}) submitted updated verification documents.", "seller-application", ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return RedirectToAction(nameof(SellerApplication));
    }

    [HttpGet, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> ApplicationDocument(long id, CancellationToken ct)
    {
        var member = await ApplicationMember(ct);
        if (member is null) return Unauthorized();
        var document = await db.SellerVerificationDocuments.AsNoTracking()
            .SingleOrDefaultAsync(d => d.Id == id && d.Request.Seller.UserId == member.UserId, ct);
        if (document is null) return NotFound();
        db.AuditLogs.Add(new() { ActorUserId = member.UserId, EntityName = "SellerVerificationDocument", EntityId = id.ToString(),
            ActionName = "verification-document-downloaded", CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync(ct);
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(document.Content, document.ContentType, document.FileName);
    }

    private async Task<User?> ApplicationMember(CancellationToken ct)
    {
        var id = await PendingSellerAccess.UserIdAsync(HttpContext);
        if (id is null && User.IsInRole("seller")) id = UserId;
        return id is null ? null : await db.Users.Include(u => u.SellerProfile)
            .SingleOrDefaultAsync(u => u.UserId == id && u.Role.RoleName == "seller" && u.AccountStatus == "active", ct);
    }

    private async Task<IActionResult> ApplicationPage(SellerVerificationForm? form, CancellationToken ct)
    {
        var member = await ApplicationMember(ct);
        if (member?.SellerProfile is not { } seller) return RedirectToAction(nameof(Login), new { role = "seller" });
        var history = await db.SellerVerificationRequests.AsNoTracking().Where(r => r.SellerId == seller.SellerId)
            .OrderByDescending(r => r.Id).Take(20).ToListAsync(ct);
        var latest = history.FirstOrDefault();
        if (latest is not null)
            latest.Documents = await db.SellerVerificationDocuments.AsNoTracking().Where(d => d.RequestId == latest.Id)
                .Select(d => new SellerVerificationDocument { Id = d.Id, Kind = d.Kind, FileName = d.FileName, Length = d.Length }).ToListAsync(ct);
        form ??= new SellerVerificationForm
        {
            LegalBusinessName = latest?.LegalBusinessName ?? seller.StoreName,
            RegistrationNumber = latest?.RegistrationNumber ?? "", BusinessAddress = latest?.BusinessAddress ?? "",
            ApplicantCapacity = latest?.ApplicantCapacity ?? "owner", RequiresActivityLicense = latest?.RequiresActivityLicense ?? false
        };
        Response.Headers["Referrer-Policy"] = "no-referrer";
        return View("~/Views/Account/SellerApplication.cshtml", new SellerVerificationPage(seller, latest, form, history));
    }
}
