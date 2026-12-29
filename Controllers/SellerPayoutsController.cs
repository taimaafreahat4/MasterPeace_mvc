using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using StockMind.Data;
using StockMind.Models;
using StockMind.Models.Database;
using StockMind.Services;

namespace StockMind.Controllers;

[Authorize, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SellerPayoutsController(StockMindDb db, SellerPayoutService eligibility, PayPalPaymentService paypal, BusinessCalendar calendar,
    ILogger<SellerPayoutsController> logger) : StockController
{
    [Authorize(Roles = "admin")]
    public Task<IActionResult> Index(CancellationToken ct, string? month = null, string? status = null, string? q = null) => List(true, ct, month: month, status: status, q: q);

    [Authorize(Roles = "admin")]
    public Task<IActionResult> Daily(DateTime? day, CancellationToken ct, string? status = null, string? q = null) => List(true, ct,
        (day ?? eligibility.DemoDay ?? calendar.ToLocal(DateTime.UtcNow).Date.AddDays(-1)).Date, status: status, q: q);

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "admin")]
    public async Task<IActionResult> Initialize(CancellationToken ct)
    {
        var applied = (await db.Database.GetAppliedMigrationsAsync(ct)).ToHashSet();
        if (!applied.Contains("20261125191550_ExistingStockMindBaseline"))
            return Problem("This does not look like the StockMind database. Payout setup was stopped.", statusCode: 409);
        var pending = (await db.Database.GetPendingMigrationsAsync(ct)).ToArray();
        var approvedPendingMigrations = new HashSet<string>(StringComparer.Ordinal)
        {
            "20261216090000_EnforceSingleActivePasswordResetToken",
            "20261224123000_AllowBundleReservationAudit",
            "20261227120000_AddSellerVerification",
            "20261228061826_AddSellerPayouts",
            "20261228062738_AddSellerPayoutReceipts",
            "20261228063734_AddDailySandboxPayouts"
        };
        if (pending.Any(m => !approvedPendingMigrations.Contains(m)))
            return Problem("Unrelated database migrations are pending. Review deployment before continuing.", statusCode: 409);
        var target = db.Database.GetMigrations().Single(m => m.EndsWith("_AddDailySandboxPayouts"));
        await db.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>().MigrateAsync(target, ct);
        return RedirectToAction(nameof(Daily));
    }

    [Authorize(Roles = "seller")]
    public Task<IActionResult> Mine(CancellationToken ct, string? month = null, string? status = null, string? q = null) => List(false, ct, month: month, status: status, q: q);

    [HttpGet, Authorize(Roles = "admin,seller")]
    public async Task<IActionResult> Receipt(Guid id, [FromServices] SellerPayoutReceiptPdf pdf, CancellationToken ct)
    {
        var p = await db.SellerPayouts.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id
            && (User.IsInRole("admin") || db.SellerProfiles.Any(s => s.SellerId == p.SellerId && s.UserId == UserId)), ct);
        if (p is null) return NotFound();
        if (!SellerPayoutReceiptPdf.IsConfirmed(p)) return Conflict("The receipt is available only after PayPal confirms SUCCESS.");
        var s = await db.MonthlyFinancialStatements.AsNoTracking().SingleAsync(s => s.StatementId == p.StatementId, ct);
        if (p.TestDay is not null)
        {
            s.NetProductSales = p.SalesSnapshot ?? 0;
            s.CommissionAmount = p.CommissionSnapshot ?? 0;
        }
        return File(pdf.Create(p, s), "application/pdf", SellerPayoutReceiptPdf.Filename(p));
    }

    private async Task<IActionResult> List(bool admin, CancellationToken ct, DateTime? day = null, string? month = null, string? status = null, string? q = null)
    {
        if (!await db.Database.SqlQueryRaw<int>("SELECT CASE WHEN COL_LENGTH(N'dbo.SellerPayouts', N'TestDay') IS NULL THEN 0 ELSE 1 END AS Value").AnyAsync(x => x == 1, ct))
        {
            ViewBag.Admin = admin;
            return View("Setup");
        }
        ViewBag.SampleDay = admin ? eligibility.DemoDay : null;
        var seller = admin ? 0 : await SellerSubscriptions.SellerId(db, UserId, ct);
        var currentMonth = calendar.MonthStart(DateTime.UtcNow);
        var selectedDayMonth = day is DateTime selectedDay ? new DateTime(selectedDay.Year, selectedDay.Month, 1) : currentMonth;
        var statements = await db.MonthlyFinancialStatements.AsNoTracking()
            .Where(s => (admin || s.SellerId == seller) && s.StatementMonth <= currentMonth
                && (day != null ? s.StatementMonth == selectedDayMonth : s.SellerEarnings != 0))
            .OrderByDescending(s => s.StatementMonth).ThenBy(s => s.StoreNameSnapshot).ToListAsync(ct);
        var payouts = await db.SellerPayouts.AsNoTracking().Where(p => p.Environment == paypal.Environment
            && p.TestDay == day && (admin || p.SellerId == seller)).ToDictionaryAsync(p => p.StatementId, ct);
        foreach (var payout in payouts.Values) ApplyDemoRecipient(payout);
        var rows = new List<SellerPayoutRow>();
        foreach (var s in statements)
        {
            if (day is DateTime date) {
                var daily = await eligibility.Daily(s, date, ct);
                if (daily.Statement.SellerEarnings != 0 || payouts.ContainsKey(s.StatementId))
                    rows.Add(new(daily.Statement, payouts.GetValueOrDefault(s.StatementId), paypal.Environment == "Sandbox" ? daily.Reason : "Daily tests require Sandbox."));
            }
            else rows.Add(new(s, payouts.GetValueOrDefault(s.StatementId), await eligibility.BlockReason(s, ct)));
        }
        var months = statements.Select(s => s.StatementMonth).Distinct().OrderByDescending(m => m).ToArray();
        month = day == null && months.Any(m => m.ToString("yyyy-MM") == month) ? month : null;
        status = status is "ready" or "paid" or "processing" or "attention" or "blocked" ? status : null;
        q = string.IsNullOrWhiteSpace(q) ? null : q.Trim()[..Math.Min(q.Trim().Length, 160)];
        var filtered = rows.Where(r => (month == null || r.Statement.StatementMonth.ToString("yyyy-MM") == month)
            && (status == null || r.State == status)
            && (q == null || r.Statement.StoreNameSnapshot.Contains(q, StringComparison.OrdinalIgnoreCase)
                || r.Payout?.RecipientEmail.Contains(q, StringComparison.OrdinalIgnoreCase) == true)).ToArray();
        return View("Index", new SellerPayoutPage(filtered, admin, paypal.PayoutsEnabled, paypal.Environment, day,
            month, status, q, months, calendar.ToLocal(DateTime.UtcNow).Date));
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "admin")]
    public async Task<IActionResult> Prepare(long statementId, DateTime? testDay, CancellationToken ct)
    {
        await using var tx = await Commerce.Lock(db);
        var s = await db.MonthlyFinancialStatements.SingleOrDefaultAsync(s => s.StatementId == statementId, ct);
        if (s is null) return NotFound();
        testDay = testDay?.Date;
        if (testDay != null && paypal.Environment != "Sandbox") return BadRequest("Daily testing is available only in Sandbox.");
        var existing = await db.SellerPayouts.SingleOrDefaultAsync(p => p.StatementId == statementId && p.Environment == paypal.Environment && p.TestDay == testDay, ct);
        if (existing is not null) return RedirectToAction(nameof(Confirm), new { id = existing.Id });
        string? reason;
        if (testDay is DateTime day) { var daily = await eligibility.Daily(s, day, ct); s = daily.Statement; reason = daily.Reason; }
        else reason = await eligibility.BlockReason(s, ct);
        if (reason is not null) return Problem(reason, statusCode: 409);
        if (!paypal.PayoutsEnabled && testDay == null) return Problem("Enable PayPal Payouts in server settings first.", statusCode: 409);
        var user = await db.SellerProfiles.Where(x => x.SellerId == s.SellerId).Select(x => x.User).SingleAsync(ct);
        var sample = eligibility.IsSample(s.SellerId, testDay);
        if (!sample && (!user.EmailVerified || !System.Net.Mail.MailAddress.TryCreate(user.Email, out _)))
            return Problem("The seller needs a verified account email before payout.", statusCode: 409);
        decimal amount;
        try { amount = paypal.ConvertFromPlanCurrency(s.SellerEarnings, "JOD"); }
        catch (InvalidOperationException) { return Problem("Configure the PayPal JOD exchange rate before preparing a payout.", statusCode: 409); }
        var p = new SellerPayout { Id = Guid.NewGuid(), StatementId = s.StatementId, SellerId = s.SellerId,
            RecipientEmail = sample ? paypal.SandboxRecipientEmail ?? SellerPayoutService.SampleRecipient : user.Email.Trim().ToLowerInvariant(), JodAmount = s.SellerEarnings,
            Amount = amount, Currency = paypal.Currency,
            Environment = paypal.Environment, PreparedBy = UserId, CreatedAt = DateTime.UtcNow };
        p.TestDay = testDay; p.SalesSnapshot = s.NetProductSales; p.CommissionSnapshot = s.CommissionAmount;
        db.SellerPayouts.Add(p);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        if (testDay.HasValue)
            return RedirectToAction(nameof(Daily), new { day = testDay.Value.ToString("yyyy-MM-dd"), review = p.Id });
        return RedirectToAction(nameof(Confirm), new { id = p.Id });
    }

    [Authorize(Roles = "admin")]
    public async Task<IActionResult> Confirm(Guid id, CancellationToken ct)
    {
        var p = await db.SellerPayouts.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, ct);
        if (p is null) return NotFound();
        ApplyDemoRecipient(p);
        var s = await db.MonthlyFinancialStatements.AsNoTracking().SingleAsync(s => s.StatementId == p.StatementId, ct);
        if (p.TestDay != null) { s.NetProductSales = p.SalesSnapshot ?? 0; s.CommissionAmount = p.CommissionSnapshot ?? 0; }
        return View(new SellerPayoutConfirmation(p, s, paypal.PayoutsEnabled && paypal.Environment == p.Environment));
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "admin")]
    public async Task<IActionResult> CheckSandbox(CancellationToken ct)
    {
        try
        {
            await paypal.VerifySandboxAsync(ct);
            return Json(new { message = "Connected to PayPal Sandbox. Payouts permission is checked on submission." });
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException or OperationCanceledException)
        {
            return Conflict(new { message = "Connection failed. Check Sandbox credentials and network access." });
        }
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "admin")]
    public async Task<IActionResult> SetTestRecipient(Guid id, string email, CancellationToken ct)
    {
        if (paypal.Environment != "Sandbox" || string.IsNullOrWhiteSpace(email) || email.Length > 254
            || !System.Net.Mail.MailAddress.TryCreate(email.Trim(), out var address)
            || address.Address != email.Trim() || IsDemoOnlyEmail(address.Address))
            return BadRequest("Enter a PayPal Sandbox account email.");


        await using var tx = await Commerce.Lock(db);
        var draft = await db.SellerPayouts.SingleOrDefaultAsync(p => p.Id == id && p.Status == "Draft"
            && p.TestDay != null && p.Environment == "Sandbox", ct);
        if (draft is null) return NotFound();
        var sample = eligibility.IsSample(draft.SellerId, draft.TestDay);
        if (!await db.SellerProfiles.AnyAsync(x => x.SellerId == draft.SellerId
            && (sample || x.User.Email.EndsWith("@stockmind.example.invalid") && x.User.EmailVerified)
            && x.VerificationStatus == "approved" && x.User.AccountStatus == "active", ct))
            return Conflict("Only daily demo drafts can use a test recipient.");

        draft.BatchId = null;
        draft.RecipientEmail = address.Address;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return RedirectToAction(nameof(Daily), new { day = draft.TestDay.Value.ToString("yyyy-MM-dd"), review = id });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "admin")]
    public IActionResult DailyOrder() => StatusCode(410,
        new { message = "Refresh Daily test to use PayPal Payouts." });

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "admin")]
    public async Task<IActionResult> Send(Guid id, bool confirmed, CancellationToken ct, string? reviewedEmail = null, decimal? reviewedAmount = null, string? orderId = null)
    {
        if (!confirmed) return BadRequest("Confirm the recipient and amount first.");
        SellerPayout p;
        await using (var tx = await Commerce.Lock(db))
        {
            p = await db.SellerPayouts.SingleAsync(p => p.Id == id, ct);
            if (p.Status != "Draft") return RedirectToAction(nameof(Confirm), new { id });
            if (orderId != null) return Conflict("Refresh the daily review before sending.");
            ApplyDemoRecipient(p);
            if (IsDemoOnlyEmail(p.RecipientEmail))
                return Problem("This demo-only email address cannot receive PayPal payouts. Use an approved seller with a real PayPal Sandbox recipient.", statusCode: 409);
            var s = await db.MonthlyFinancialStatements.SingleAsync(s => s.StatementId == p.StatementId, ct);
            string? reason;
            if (p.TestDay is DateTime day) {
                if (p.Environment != "Sandbox" || paypal.Environment != "Sandbox") return BadRequest("Daily payouts cannot send live money.");
                var daily = await eligibility.Daily(s, day, ct); s = daily.Statement; reason = daily.Reason;
            } else reason = await eligibility.BlockReason(s, ct);
            if (reason is not null || p.JodAmount != s.SellerEarnings) return Problem(reason ?? "Amount changed.", statusCode: 409);
            var sandboxDay = p.TestDay.HasValue && p.Environment == "Sandbox";
            var sample = sandboxDay && eligibility.IsSample(p.SellerId, p.TestDay);
            if (sample && (p.SalesSnapshot != s.NetProductSales || p.CommissionSnapshot != s.CommissionAmount
                || p.Currency != paypal.Currency || p.Amount != paypal.ConvertFromPlanCurrency(s.SellerEarnings, "JOD")))
                return Conflict("Demo amounts changed. Review the original draft.");
            if (sandboxDay && (reviewedAmount != p.JodAmount || p.Currency != paypal.Currency
                || p.Amount != paypal.ConvertFromPlanCurrency(s.SellerEarnings, "JOD")))
                return Conflict("Amount changed. Reopen the daily review before sending.");
            if (sandboxDay && reviewedEmail != p.RecipientEmail)
                return Conflict("Recipient changed. Reopen the daily review.");
            if (!await db.SellerProfiles.AnyAsync(x => x.SellerId == p.SellerId && x.VerificationStatus == "approved"
                && x.User.AccountStatus == "active" && (sample || x.User.EmailVerified && (x.User.Email == p.RecipientEmail
                    || sandboxDay && x.User.Email.EndsWith("@stockmind.example.invalid"))), ct))
                return Problem("The seller account or verified recipient email changed. Review this transfer before sending.", statusCode: 409);
            if (!paypal.PayoutsEnabled || p.Environment != paypal.Environment) return Problem("PayPal Payouts configuration changed.", statusCode: 409);
            p.BatchId = null;
            p.Status = "Submitting"; p.SentAt = DateTime.UtcNow; p.SentBy = UserId;
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        // The committed record is the only send attempt. A timeout never enables another transfer.
        try
        {
            p.BatchId = await paypal.SendPayoutAsync(p, ct);
            p.Status = "Processing";
            if (p.TestDay.HasValue)
            {
                var result = await paypal.CheckPayoutAsync(p, ct);
                p.Status = result.Status;
                p.ItemId = result.ItemId;
                p.CheckedAt = DateTime.UtcNow;
                if (result.Status == "SUCCESS") p.PaidAt = p.CheckedAt;
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or OperationCanceledException or System.Text.Json.JsonException)
        {
            p.Status = p.BatchId is null ? "Unknown" : "Processing";
            logger.LogWarning("Payout {PayoutId} requires provider reconciliation ({FailureType}).", p.Id, ex.GetType().Name);
        }
        await db.SaveChangesAsync(CancellationToken.None);
        return RedirectToAction(nameof(Confirm), new { id });
    }

    private void ApplyDemoRecipient(SellerPayout payout)
    {
        var recipient = paypal.SandboxRecipientEmail;
        if (recipient is not null && paypal.Environment == "Sandbox" && payout.Environment == "Sandbox"
            && payout.Status == "Draft" && payout.SentAt == null && eligibility.IsSample(payout.SellerId, payout.TestDay)
            && (IsDemoOnlyEmail(payout.RecipientEmail) || payout.BatchId?.StartsWith("order:", StringComparison.Ordinal) == true))
            payout.RecipientEmail = recipient;
    }

    private static bool IsDemoOnlyEmail(string email) =>
        email.Trim().EndsWith(".invalid", StringComparison.OrdinalIgnoreCase);

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "admin")]
    public async Task<IActionResult> Refresh(Guid id, CancellationToken ct)
    {
        await using var tx = await Commerce.Lock(db);
        var p = await db.SellerPayouts.SingleAsync(p => p.Id == id, ct);
        if (p.BatchId is null || p.Status == "Draft") return RedirectToAction(nameof(Confirm), new { id });
        try
        {
            var result = p.BatchId.StartsWith("order:", StringComparison.Ordinal)
                ? await paypal.DailyCheckoutStatusAsync(p, ct)
                : await paypal.CheckPayoutAsync(p, ct);
            p.Status = result.Status; p.ItemId = result.ItemId; p.CheckedAt = DateTime.UtcNow;
            p.PaidAt = result.Status == "SUCCESS" ? p.PaidAt ?? DateTime.UtcNow : null;
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException or FormatException or KeyNotFoundException)
        {
            TempData["PayoutMessage"] = "Could not verify the transfer. Check PayPal and retry the status check; do not send a new payment.";
        }
        return RedirectToAction(nameof(Confirm), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "admin")]
    public async Task<IActionResult> Recover(Guid id, string batchId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(batchId) || batchId.Length > 64 || !batchId.All(char.IsAsciiLetterOrDigit)) return BadRequest();
        await using var tx = await Commerce.Lock(db);
        var p = await db.SellerPayouts.SingleAsync(p => p.Id == id, ct);
        if (p.BatchId is not null || p.Status is not ("Unknown" or "Submitting")) return RedirectToAction(nameof(Confirm), new { id });
        // A recovered reference is accepted only after PayPal verifies the original recipient,
        // amount and unique sender item id. This endpoint never sends funds.
        p.BatchId = batchId;
        try
        {
            var result = await paypal.CheckPayoutAsync(p, ct);
            p.Status = result.Status; p.ItemId = result.ItemId; p.CheckedAt = DateTime.UtcNow;
            p.PaidAt = result.Status == "SUCCESS" ? DateTime.UtcNow : null;
            await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException or FormatException or KeyNotFoundException)
        {
            TempData["PayoutMessage"] = "The original transfer could not be verified. Check the PayPal batch reference and environment.";
        }
        return RedirectToAction(nameof(Confirm), new { id });
    }
}
