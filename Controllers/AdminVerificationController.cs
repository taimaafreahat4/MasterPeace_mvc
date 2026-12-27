using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StockMind.Data;
using StockMind.Models;
using StockMind.Services;

namespace StockMind.Controllers;

[Authorize(Roles = "admin")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AdminVerificationController(StockMindDb db) : StockController
{
    [HttpGet]
    public async Task<IActionResult> Index(string status = "submitted", CancellationToken ct = default)
    {
        if (status is not ("submitted" or "approved" or "changes_requested" or "rejected" or "all")) status = "submitted";
        ViewBag.Status = status;
        var requests = db.SellerVerificationRequests.AsNoTracking().Include(r => r.Seller).ThenInclude(s => s.User)
            .Where(r => !db.SellerVerificationRequests.Any(n => n.SellerId == r.SellerId && n.Id > r.Id));
        if (status != "all") requests = requests.Where(r => r.Status == status);
        return View(await requests.OrderByDescending(r => r.SubmittedAt).Take(200).ToListAsync(ct));
    }

    [HttpGet]
    public async Task<IActionResult> Details(long? id, long? sellerId, CancellationToken ct)
    {
        var query = db.SellerVerificationRequests.AsNoTracking();
        var requestId = id ?? await query.Where(r => r.SellerId == sellerId).OrderByDescending(r => r.Id)
            .Select(r => (long?)r.Id).FirstOrDefaultAsync(ct);
        if (requestId is null)
        {
            ViewBag.NoSubmission = true;
            return View("Index", new List<SellerVerificationRequest>());
        }
        return await ReviewPage(requestId.Value, ct);
    }

    [HttpPost]
    public async Task<IActionResult> Review(SellerVerificationReviewForm form, CancellationToken ct)
    {
        await using var transaction = await Commerce.Lock(db);
        var request = await db.SellerVerificationRequests.Include(r => r.Seller).Include(r => r.Documents)
            .SingleOrDefaultAsync(r => r.Id == form.Id, ct);
        if (request is null) return NotFound();
        if (request.Status != "submitted" || await db.SellerVerificationRequests.AnyAsync(r => r.SellerId == request.SellerId && r.Id > request.Id, ct))
            return Conflict("This request has already been reviewed or replaced. Refresh the review queue.");
        if (form.Decision == "approved")
        {
            if (!SellerVerificationUploads.HasRequiredDocuments(request)) ModelState.AddModelError("", "The required documents are missing.");
            if (!form.RegistryChecked || !form.IdentityChecked
                || request.ApplicantCapacity == "representative" && !form.AuthorityChecked
                || request.RequiresActivityLicense && !form.LicenseChecked)
                ModelState.AddModelError("", "Complete the required document checks before approving this seller.");
            if (!await db.Users.AnyAsync(u => u.UserId == request.Seller.UserId && u.AccountStatus == "active", ct))
                ModelState.AddModelError("", "Activate the seller's account before approval.");
        }
        else if (string.IsNullOrWhiteSpace(form.Notes)) ModelState.AddModelError(nameof(form.Notes), "Explain what the seller needs to change or why the request was declined.");
        if (!ModelState.IsValid) return await ReviewPage(request.Id, ct);
        request.Status = form.Decision;
        request.ReviewNotes = form.Notes?.Trim();
        request.ReviewedAt = DateTime.UtcNow;
        request.ReviewedByUserId = UserId;
        request.RegistryChecked = form.RegistryChecked;
        request.IdentityChecked = form.IdentityChecked;
        request.AuthorityChecked = form.AuthorityChecked;
        request.LicenseChecked = form.LicenseChecked;
        request.Seller.VerificationStatus = form.Decision == "approved" ? "approved" : form.Decision == "rejected" ? "rejected" : "pending";
        db.Notifications.Add(new() { UserId = request.Seller.UserId, Title = "Business verification: " + SellerVerificationLabels.Status(form.Decision),
            Body = (form.Decision == "approved" ? "Your seller application is approved. Sign in to set up your store."
                : "Sign in with your registered credentials to view your application decision and submit updated documents."), NotificationType = "seller" });
        db.AuditLogs.Add(new() { ActorUserId = UserId, EntityName = "SellerVerificationRequest", EntityId = request.Id.ToString(),
            ActionName = "verification-" + form.Decision, CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return RedirectToAction(nameof(Details), new { id = request.Id });
    }

    private async Task<IActionResult> ReviewPage(long id, CancellationToken ct)
    {
        var request = await db.SellerVerificationRequests.AsNoTracking().Include(r => r.Seller).ThenInclude(s => s.User)
            .SingleOrDefaultAsync(r => r.Id == id, ct);
        if (request is null) return NotFound();
        request.Documents = await db.SellerVerificationDocuments.AsNoTracking().Where(d => d.RequestId == id)
            .Select(d => new SellerVerificationDocument { Id = d.Id, Kind = d.Kind, FileName = d.FileName, Length = d.Length }).ToListAsync(ct);
        ViewBag.History = await db.SellerVerificationRequests.AsNoTracking().Where(r => r.SellerId == request.SellerId && r.Id != id)
            .OrderByDescending(r => r.Id).Take(20).ToListAsync(ct);
        return View("Details", request);
    }

    [HttpGet]
    public async Task<IActionResult> Document(long id, CancellationToken ct)
    {
        var document = await db.SellerVerificationDocuments.AsNoTracking().SingleOrDefaultAsync(d => d.Id == id, ct);
        if (document is null) return NotFound();
        db.AuditLogs.Add(new() { ActorUserId = UserId, EntityName = "SellerVerificationDocument", EntityId = id.ToString(),
            ActionName = "verification-document-reviewed", CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync(ct);
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(document.Content, document.ContentType, document.FileName);
    }
}
