using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StockMind.Data;
using StockMind.Models;
using StockMind.Models.Database;
using StockMind.Services;

namespace StockMind.Controllers;

[Authorize(Roles = "seller")]
public sealed class SellerFinanceController(
    StockMindDb db,
    BusinessCalendar calendar,
    PayPalPaymentService payPal,
    ILogger<SellerFinanceController> logger) : StockController
{
    public async Task<IActionResult> Index()
    {
        var seller = await db.SellerProfiles.AsNoTracking().SingleAsync(x => x.UserId == UserId);
        var statements = await db.MonthlyFinancialStatements.AsNoTracking().Where(x => x.SellerId == seller.SellerId)
            .OrderByDescending(x => x.StatementMonth).ToListAsync();
        var currentMonth = calendar.MonthStart(DateTime.UtcNow);
        var current = await db.MarketplaceCommissionEntries.AsNoTracking().Where(x => x.SellerId == seller.SellerId
            && x.SettlementMonth == currentMonth).ToListAsync();
        var payments = await db.CommissionPaymentBatches.AsNoTracking().Where(x => x.SellerId == seller.SellerId)
            .OrderByDescending(x => x.CreatedAtUtc).Take(12).ToListAsync();
        var payable = PayableBalance(statements);
        var model = new SellerStatementsPage(seller, statements, currentMonth,
            current.Sum(x => x.NetProductSales), current.Sum(x => x.CommissionAmount), current.Sum(x => x.SellerEarnings),
            payable, payments);

        ViewBag.PayPalCurrency = payPal.Currency;
        ViewBag.PayPalClientId = payPal.ClientId;
        ViewBag.PayPalAvailable = payPal.IsConfigured;
        ViewBag.PayPalAmount = 0m;
        ViewBag.PayPalIssue = null;
        ViewBag.PayPalOrderId = null;
        ViewBag.PayPalPaymentId = null;
        if (payable > 0 && payPal.IsConfigured)
        {
            try
            {
                ViewBag.PayPalAmount = payPal.ConvertFromPlanCurrency(payable, "JOD");
                var pending = payments.FirstOrDefault(x => x.PaymentStatus is "Pending" or "Capturing"
                    && x.CreatedAtUtc >= DateTime.UtcNow.AddMinutes(-45)
                    && x.JodAmount == payable && !string.IsNullOrWhiteSpace(x.PayPalOrderId));
                if (pending is not null)
                {
                    ViewBag.PayPalOrderId = pending.PayPalOrderId;
                    ViewBag.PayPalPaymentId = pending.CommissionPaymentBatchId;
                    ViewBag.PayPalAmount = pending.PayPalAmount;
                    ViewBag.PayPalCurrency = pending.PayPalCurrency;
                }
            }
            catch (InvalidOperationException)
            {
                ViewBag.PayPalAvailable = false;
                ViewBag.PayPalIssue = "PayPal is missing the JOD exchange-rate setting.";
            }
        }
        else if (!payPal.IsConfigured)
        {
            ViewBag.PayPalIssue = "PayPal is not configured yet. Ask the site administrator to finish setup.";
        }

        ViewBag.PaymentSucceeded = string.Equals(Request.Query["payment"], "success", StringComparison.OrdinalIgnoreCase);
        return View(model);
    }

    public async Task<IActionResult> Statement(long id)
    {
        var sellerId = await db.SellerProfiles.Where(x => x.UserId == UserId).Select(x => (long?)x.SellerId).SingleAsync();
        var statement = await db.MonthlyFinancialStatements.AsNoTracking()
            .SingleOrDefaultAsync(x => x.StatementId == id && x.SellerId == sellerId);
        if (statement is null) return NotFound();
        var entries = await db.MarketplaceCommissionEntries.AsNoTracking().Where(x => x.SellerId == sellerId
            && x.SettlementMonth == statement.StatementMonth).OrderBy(x => x.EligibilityAt).ToListAsync();
        var receipts = await db.SettlementReceipts.AsNoTracking().Where(x => x.StatementId == id && x.ReceiptStatus == "Confirmed")
            .OrderByDescending(x => x.RecordedAt).ToListAsync();
        return View(new StatementDetail(statement, entries, receipts));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PreparePayPalPayment(CancellationToken cancellationToken)
    {
        if (!payPal.IsConfigured)
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { error = "PayPal is not configured yet. Please contact the site administrator." });

        var seller = await db.SellerProfiles.AsNoTracking().SingleAsync(x => x.UserId == UserId, cancellationToken);
        CommissionPaymentBatch batch;
        await using (var transaction = await Commerce.Lock(db))
        {
            var statements = await db.MonthlyFinancialStatements.Where(x => x.SellerId == seller.SellerId
                    && x.FinalizedAt != null && x.OutstandingAmount > 0)
                .OrderBy(x => x.StatementMonth).ToListAsync(cancellationToken);
            var due = statements.Sum(x => x.OutstandingAmount);
            if (due <= 0)
                return Conflict(new { error = "There is no finalized commission balance to pay." });

            decimal paypalAmount;
            try { paypalAmount = payPal.ConvertFromPlanCurrency(due, "JOD"); }
            catch (InvalidOperationException)
            {
                return StatusCode(StatusCodes.Status503ServiceUnavailable,
                    new { error = "PayPal is missing the JOD exchange-rate setting." });
            }

            var active = await db.CommissionPaymentBatches.Where(x => x.SellerId == seller.SellerId
                    && (x.PaymentStatus == "Creating" || x.PaymentStatus == "Pending" || x.PaymentStatus == "Capturing")
                    && x.CreatedAtUtc >= DateTime.UtcNow.AddMinutes(-45))
                .OrderByDescending(x => x.CreatedAtUtc).FirstOrDefaultAsync(cancellationToken);
            if (active is not null)
            {
                if ((active.PaymentStatus is "Pending" or "Capturing") && active.JodAmount == due
                    && active.PayPalCurrency == payPal.Currency && !string.IsNullOrWhiteSpace(active.PayPalOrderId))
                {
                    await transaction.CommitAsync(cancellationToken);
                    return Json(new { paymentId = active.CommissionPaymentBatchId, orderId = active.PayPalOrderId });
                }

                if (active.PaymentStatus == "Creating")
                    return Conflict(new { error = "A PayPal checkout is already being prepared. Refresh this page and try again." });

                if (active.PaymentStatus == "Capturing")
                    return Conflict(new { error = "A PayPal payment is being confirmed. Reopen this page in a moment to check its status." });

                active.PaymentStatus = "Cancelled";
            }

            batch = new CommissionPaymentBatch
            {
                CommissionPaymentBatchId = Guid.NewGuid(),
                SellerId = seller.SellerId,
                JodAmount = due,
                PayPalAmount = paypalAmount,
                PayPalCurrency = payPal.Currency,
                PaymentStatus = "Creating",
                CreatedAtUtc = DateTime.UtcNow
            };
            db.CommissionPaymentBatches.Add(batch);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        string orderId;
        try
        {
            orderId = await payPal.CreateOrderAsync(batch.CommissionPaymentBatchId, batch.PayPalAmount,
                batch.PayPalCurrency, "StockMind platform commission", cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException)
        {
            await MarkPaymentFailedAsync(batch.CommissionPaymentBatchId, cancellationToken);
            logger.LogWarning(exception, "Could not create a PayPal order for seller {SellerId} commission batch {BatchId}.",
                seller.SellerId, batch.CommissionPaymentBatchId);
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { error = "PayPal could not prepare this payment. Please try again shortly." });
        }

        batch.PayPalOrderId = orderId;
        batch.PaymentStatus = "Pending";
        await db.SaveChangesAsync(cancellationToken);
        return Json(new { paymentId = batch.CommissionPaymentBatchId, orderId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CapturePayPalPayment(Guid paymentId, string orderId,
        CancellationToken cancellationToken)
    {
        if (paymentId == Guid.Empty || string.IsNullOrWhiteSpace(orderId))
            return BadRequest(new { error = "The PayPal payment details are incomplete." });

        var seller = await db.SellerProfiles.AsNoTracking().SingleAsync(x => x.UserId == UserId, cancellationToken);
        CommissionPaymentBatch batch;
        await using (var transaction = await Commerce.Lock(db))
        {
            var payment = await db.CommissionPaymentBatches.SingleOrDefaultAsync(x => x.CommissionPaymentBatchId == paymentId
                && x.SellerId == seller.SellerId, cancellationToken);
            if (payment is null) return NotFound(new { error = "The PayPal payment was not found." });
            batch = payment;
            if (!string.Equals(batch.PayPalOrderId, orderId, StringComparison.Ordinal))
                return BadRequest(new { error = "This PayPal order does not match the saved commission payment." });
            if (batch.PaymentStatus == "Captured")
            {
                await transaction.CommitAsync(cancellationToken);
                return Json(new { redirectUrl = Url.Action(nameof(Index), new { payment = "success" }) });
            }
            if (batch.PaymentStatus is not ("Pending" or "Capturing"))
                return Conflict(new { error = "This PayPal checkout is no longer active. Start a new payment." });

            var openStatements = await db.MonthlyFinancialStatements.Where(x => x.SellerId == seller.SellerId
                    && x.FinalizedAt != null && x.OutstandingAmount > 0)
                .ToListAsync(cancellationToken);
            var currentDue = openStatements.Sum(x => x.OutstandingAmount);
            if (currentDue != batch.JodAmount)
            {
                if (batch.PaymentStatus == "Capturing")
                    return Conflict(new { error = "This PayPal payment is being verified. Refresh the page shortly before starting another payment." });
                batch.PaymentStatus = "Cancelled";
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return Conflict(new { error = "Your commission balance changed since checkout began. Refresh the page to pay the updated total." });
            }

            if (batch.PaymentStatus == "Pending")
            {
                batch.PaymentStatus = "Capturing";
                await db.SaveChangesAsync(cancellationToken);
            }
            await transaction.CommitAsync(cancellationToken);
        }

        PayPalCaptureResult capture;
        try
        {
            capture = await payPal.CaptureOrderAsync(orderId, batch.CommissionPaymentBatchId, cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException)
        {
            logger.LogWarning(exception, "Could not confirm PayPal order {OrderId} for commission batch {BatchId}.",
                orderId, paymentId);
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { error = "PayPal could not confirm the payment. Try again; the same order will be checked safely." });
        }

        if (!string.Equals(capture.Status, "COMPLETED", StringComparison.OrdinalIgnoreCase))
        {
            if (string.Equals(capture.Status, "DECLINED", StringComparison.OrdinalIgnoreCase))
                await MarkPaymentFailedAsync(batch.CommissionPaymentBatchId, cancellationToken);
            return BadRequest(new { error = "PayPal has not completed this payment. Your statements remain unpaid." });
        }

        if (string.IsNullOrWhiteSpace(capture.CaptureId) || capture.Amount != batch.PayPalAmount
            || !string.Equals(capture.Currency, batch.PayPalCurrency, StringComparison.OrdinalIgnoreCase))
        {
            await using var reviewTransaction = await Commerce.Lock(db);
            var reviewBatch = await db.CommissionPaymentBatches.SingleAsync(
                x => x.CommissionPaymentBatchId == batch.CommissionPaymentBatchId, cancellationToken);
            reviewBatch.PaymentStatus = "CapturedReview";
            reviewBatch.PayPalCaptureId = capture.CaptureId;
            reviewBatch.CapturedAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            await reviewTransaction.CommitAsync(cancellationToken);
            logger.LogError("PayPal captured an unexpected amount for commission batch {BatchId}. Manual review is required.", paymentId);
            return Conflict(new { error = "PayPal captured a different amount than expected. The payment is saved for administrator review." });
        }

        await using var settlementTransaction = await Commerce.Lock(db);
        batch = await db.CommissionPaymentBatches.SingleAsync(
            x => x.CommissionPaymentBatchId == paymentId && x.SellerId == seller.SellerId, cancellationToken);
        if (batch.PaymentStatus == "Captured")
        {
            await settlementTransaction.CommitAsync(cancellationToken);
            return Json(new { redirectUrl = Url.Action(nameof(Index), new { payment = "success" }) });
        }
        var remaining = batch.JodAmount;
        var now = DateTime.UtcNow;
        var statements = await db.MonthlyFinancialStatements.Where(x => x.SellerId == seller.SellerId
                && x.FinalizedAt != null && x.OutstandingAmount > 0)
            .OrderBy(x => x.StatementMonth).ToListAsync(cancellationToken);
        if (statements.Sum(x => x.OutstandingAmount) < remaining)
        {
            batch.PaymentStatus = "CapturedReview";
            batch.PayPalCaptureId = capture.CaptureId;
            batch.CapturedAtUtc = now;
            db.AuditLogs.Add(new()
            {
                ActorUserId = UserId,
                EntityName = "CommissionPaymentBatches",
                EntityId = batch.CommissionPaymentBatchId.ToString("N"),
                ActionName = "paypal-commission-requires-review"
            });
            await db.SaveChangesAsync(cancellationToken);
            await settlementTransaction.CommitAsync(cancellationToken);
            logger.LogError("PayPal captured commission batch {BatchId}, but the payable ledger balance changed before settlement.", paymentId);
            return Conflict(new { error = "PayPal completed the payment, but the statements need administrator review." });
        }
        foreach (var statement in statements)
        {
            if (remaining <= 0) break;
            var amount = Math.Min(remaining, statement.OutstandingAmount);
            if (amount <= 0) continue;
            db.SettlementReceipts.Add(new SettlementReceipt
            {
                StatementId = statement.StatementId,
                Amount = amount,
                Currency = "JOD",
                PaymentMethod = "paypal",
                ExternalReference = capture.CaptureId,
                ReceiptStatus = "Confirmed",
                Notes = $"Verified PayPal commission payment {paymentId:N}.",
                RecordedByUserId = UserId,
                RecordedAt = now,
                ConfirmedByUserId = UserId,
                ConfirmedAt = now
            });
            statement.SettledAmount += amount;
            statement.OutstandingAmount = Math.Max(0, statement.CommissionAmount - statement.SettledAmount);
            statement.LastSettlementAt = now;
            statement.StatementStatus = statement.OutstandingAmount == 0 ? "Settled" : "Awaiting Settlement";
            remaining -= amount;
        }

        if (remaining != 0)
            throw new InvalidOperationException("The verified PayPal commission amount could not be fully allocated to statements.");

        batch.PaymentStatus = "Captured";
        batch.PayPalCaptureId = capture.CaptureId;
        batch.CapturedAtUtc = now;
        db.AuditLogs.Add(new()
        {
            ActorUserId = UserId,
            EntityName = "CommissionPaymentBatches",
            EntityId = batch.CommissionPaymentBatchId.ToString("N"),
            ActionName = "paypal-commission-captured"
        });
        await db.SaveChangesAsync(cancellationToken);
        await settlementTransaction.CommitAsync(cancellationToken);
        return Json(new { redirectUrl = Url.Action(nameof(Index), new { payment = "success" }) });
    }

    private async Task MarkPaymentFailedAsync(Guid paymentId, CancellationToken cancellationToken)
    {
        var batch = await db.CommissionPaymentBatches.SingleOrDefaultAsync(x => x.CommissionPaymentBatchId == paymentId,
            cancellationToken);
        if (batch is null || batch.PaymentStatus is not ("Creating" or "Capturing")) return;
        batch.PaymentStatus = "Failed";
        await db.SaveChangesAsync(cancellationToken);
    }

    private static decimal PayableBalance(IEnumerable<MonthlyFinancialStatement> statements)
        => statements.Where(x => x.FinalizedAt is not null && x.OutstandingAmount > 0)
            .Sum(x => x.OutstandingAmount);
}
