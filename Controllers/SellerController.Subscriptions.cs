using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using StockMind.Data;
using StockMind.Models;
using StockMind.Models.Database;

namespace StockMind.Controllers;

public sealed partial class SellerController
{
    public async Task<IActionResult> Plans(long? productId, bool required = false)
    {
        var seller = await SellerSubscriptions.SellerId(db, UserId);
        var remaining = await SellerSubscriptions.FreeTrialsRemaining(db, seller);
        ViewBag.Demo = environment.IsDevelopment();

        // A CliQ Sandbox call that timed out before returning a provider reference
        // cannot be verified or resumed. Release these abandoned requests so they
        // do not permanently hide the plan selection from the seller.
        var abandonedSandboxCutoff = DateTime.UtcNow.AddMinutes(-5);
        var abandonedSandboxPayments = await db.Payments.Include(p => p.Subscription)
            .Where(p => p.SubscriptionId != null && p.Subscription!.SellerId == seller
                && p.Subscription.Status == "scheduled"
                && (p.PaymentMethod == "jopacc-cliq" || p.PaymentMethod == "paypal")
                && p.PaymentStatus == "pending" && (p.ProviderReference == null || p.ProviderReference == "")
                && p.CreatedAt < abandonedSandboxCutoff
                && !p.Subscription.Payments.Any(other => other.PaymentStatus == "paid"
                    || (other.PaymentStatus == "pending" && (other.PaymentMethod != "jopacc-cliq" && other.PaymentMethod != "paypal"
                        || (other.ProviderReference != null && other.ProviderReference != "")))))
            .ToListAsync();
        foreach (var payment in abandonedSandboxPayments)
        {
            payment.PaymentStatus = "failed";
            if (payment.Subscription?.Status == "scheduled") payment.Subscription.Status = "cancelled";
        }
        if (abandonedSandboxPayments.Count > 0) await db.SaveChangesAsync();

        var history = await PlanHistory(seller).ToListAsync();
        ViewBag.PendingCheckoutId = await db.Set<SubscriptionCheckout>().AsNoTracking()
            .Where(c => c.Subscription.SellerId == seller && c.Subscription.Status == "scheduled")
            .OrderByDescending(c => c.SubscriptionId)
            .Select(c => (Guid?)c.CheckoutId)
            .FirstOrDefaultAsync();
        var reports = await db.RecommendationAnalyses.AsNoTracking().Where(r => r.SellerId == seller)
            .OrderByDescending(r => r.RecommendationId)
            .Select(r => new SellerAnalysisSummary(r.RecommendationId, r.ProductName, r.SuggestedAction)).Take(20).ToListAsync();
        ViewBag.PremiumActive = await SellerSubscriptions.HasPremium(db, seller, DateTime.UtcNow, environment.IsDevelopment());
        ViewBag.Required = required;
        return View(new SellerPlans(await SellerSubscriptions.Plans(db).ToListAsync(), history,
            remaining, productId, reports));
    }

    [HttpGet]
    public async Task<IActionResult> SubscriptionHistory(long? productId, CancellationToken cancellationToken)
    {
        var sellerId = await SellerSubscriptions.SellerId(db, UserId, cancellationToken);
        ViewBag.ProductId = productId;
        return View(await PlanHistory(sellerId).ToListAsync(cancellationToken));
    }

    private IQueryable<Subscription> PlanHistory(long sellerId) => db.Subscriptions.AsNoTracking()
        .Where(s => s.SellerId == sellerId).Include(s => s.Plan).Include(s => s.Payments)
        .OrderByDescending(s => s.EndAt).ThenByDescending(s => s.SubscriptionId);

    [HttpPost]
    public async Task<IActionResult> StartFreePlan(long? productId)
    {
        await using var transaction = await Commerce.Lock(db);
        var seller = await SellerSubscriptions.SellerId(db, UserId);
        var free = await db.Set<SellerFreePlan>().FindAsync(seller);
        if (free is null)
        {
            db.Add(new SellerFreePlan { SellerId = seller });
            await db.SaveChangesAsync();
            free = await db.Set<SellerFreePlan>().FindAsync(seller);
        }
        if ((free?.AiTrialRunsUsed ?? 0) >= 2
            && !await SellerSubscriptions.HasPremium(db, seller, DateTime.UtcNow, environment.IsDevelopment()))
        {
            await transaction.CommitAsync();
            return RedirectToAction(nameof(Plans), new { productId, required = true });
        }
        await transaction.CommitAsync();
        return RedirectToAction(nameof(Tools), new { selected = true, productId });
    }

    [HttpGet]
    public async Task<IActionResult> PlanCheckout(int id, long? productId, string? plan)
    {
        var plans = await SellerSubscriptions.Plans(db).ToListAsync();
        var selected = id != 0 ? plans.SingleOrDefault(p => p.PlanId == id)
            : plans.FirstOrDefault(p => p.DurationMonths == (plan switch { "three" => 3, "six" => 6, _ => 1 }));
        if (selected is null) return NotFound();
        var seller = await db.SellerProfiles.AsNoTracking().Include(s => s.User).SingleAsync(s => s.UserId == UserId);
        return ShowCheckout(new SubscriptionCheckoutForm
        {
            CheckoutId = Guid.NewGuid(), PlanId = selected.PlanId, ProductId = productId, FullName = seller.User.FullName,
            Email = seller.User.Email, StoreName = seller.StoreName, Country = seller.Country ?? "Jordan"
        }, plans);
    }

    [HttpPost]
    public async Task<IActionResult> PlanCheckout(SubscriptionCheckoutForm form, CancellationToken cancellationToken)
    {
        var plans = await SellerSubscriptions.Plans(db).ToListAsync();
        var plan = plans.SingleOrDefault(p => p.PlanId == form.PlanId);
        if (plan is null) return BadRequest();
        if (form.CheckoutId == Guid.Empty) return BadRequest();
        var useCliqSandbox = form.PaymentMethod == "jopacc-cliq";
        var usePayPal = form.PaymentMethod == "paypal";
        if (useCliqSandbox && !joPacc.SandboxEnabled) return NotFound();
        if (usePayPal && !payPal.IsConfigured)
            ModelState.AddModelError(nameof(form.PaymentMethod), "PayPal is not configured yet. Choose manual payment or contact the administrator.");
        if (usePayPal)
        {
            try { _ = payPal.ConvertFromPlanCurrency(plan.Price, plan.Currency); }
            catch (InvalidOperationException ex) { ModelState.AddModelError(nameof(form.PaymentMethod), ex.Message); }
        }
        if (!useCliqSandbox && !usePayPal && form.PaymentMethod is not ("demo" or "manual"))
            ModelState.AddModelError(nameof(form.PaymentMethod), "Choose a valid payment option.");
        if (!form.Confirm) ModelState.AddModelError(nameof(form.Confirm), "Confirm the order to continue.");
        if (!ModelState.IsValid) return ShowCheckout(form, plans);

        await using var transaction = await Commerce.Lock(db);
        var seller = await db.SellerProfiles.SingleAsync(s => s.UserId == UserId);
        var existing = await db.Set<SubscriptionCheckout>().AsNoTracking().Include(c => c.Subscription)
            .ThenInclude(s => s.Payments)
            .SingleOrDefaultAsync(c => c.CheckoutId == form.CheckoutId);
        if (existing is not null)
        {
            if (existing.Subscription.SellerId != seller.SellerId) return NotFound();
            var retryPayment = existing.Subscription.Payments.FirstOrDefault(p => p.PaymentMethod == "jopacc-cliq"
                && p.PaymentStatus == "pending" && string.IsNullOrWhiteSpace(p.ProviderReference));
            var paypalPayment = existing.Subscription.Payments.FirstOrDefault(p => p.PaymentMethod == "paypal"
                && p.PaymentStatus == "pending" && !string.IsNullOrWhiteSpace(p.ProviderReference));
            await transaction.CommitAsync();
            if (useCliqSandbox && retryPayment is not null)
                return await InitiateCliq(retryPayment, plan, form, plans, cancellationToken);
            if (usePayPal && paypalPayment is not null)
                return ShowCheckout(form, plans, paypalPayment.ProviderReference);
            return RedirectToAction(nameof(PlanConfirmation), new { id = form.CheckoutId, productId = form.ProductId });
        }

        var demo = environment.IsDevelopment() && form.PaymentMethod == "demo";
        if (!demo && seller.VerificationStatus != "approved") return Forbid();
        if (await db.Subscriptions.AnyAsync(s => s.SellerId == seller.SellerId && s.Status == "scheduled"))
        {
            ModelState.AddModelError("", "A subscription request is already awaiting confirmation.");
            return ShowCheckout(form, plans);
        }
        var now = DateTime.UtcNow;
        var premium = SellerSubscriptions.Premium(db, seller.SellerId, demo);
        if (await premium.AnyAsync(s => s.StartAt > now))
        {
            ModelState.AddModelError("", "Your next Premium plan is already scheduled.");
            return ShowCheckout(form, plans);
        }

        var start = await premium.Where(s => s.EndAt > now).MaxAsync(s => (DateTime?)s.EndAt) ?? now;
        var subscription = new Subscription
        {
            SellerId = seller.SellerId, PlanId = plan.PlanId, Status = demo ? "active" : "scheduled",
            StartAt = start, EndAt = start.AddMonths(plan.DurationMonths), PricePaid = 0
        };
        db.Add(new SubscriptionCheckout
        {
            CheckoutId = form.CheckoutId, Subscription = subscription, FullName = form.FullName.Trim(),
            Email = form.Email.Trim(), StoreName = form.StoreName?.Trim(), Country = form.Country.Trim(), IsDemo = demo
        });
        var payment = new Payment
        {
            Subscription = subscription, UserId = UserId, Amount = demo ? 0 : plan.Price, Currency = plan.Currency,
            PaymentMethod = demo ? "demo" : useCliqSandbox ? "jopacc-cliq" : usePayPal ? "paypal" : "manual",
            PaymentStatus = demo ? "paid" : "pending", PaidAt = demo ? now : null
        };
        db.Payments.Add(payment);
        if (!demo && payment.PaymentMethod == "manual")
            await StockMind.Services.AdminNotifications.QueueAsync(db, "AI subscription payment needs review",
                $"{seller.StoreName} submitted a manual {plan.PlanName} subscription payment request.", "subscription-payment", cancellationToken);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        if (useCliqSandbox)
            return await InitiateCliq(payment, plan, form, plans, cancellationToken);
        if (usePayPal)
            return await InitiatePayPal(payment, plan, form, plans, cancellationToken);
        return RedirectToAction(nameof(PlanConfirmation), new { id = form.CheckoutId, productId = form.ProductId });
    }

    [HttpPost]
    public async Task<IActionResult> CapturePayPal(string orderId, Guid checkoutId, long? productId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(orderId)) return BadRequest(new { error = "Missing PayPal order id." });

        var payment = await db.Payments.Include(p => p.Subscription)
            .SingleOrDefaultAsync(p => p.UserId == UserId && p.PaymentMethod == "paypal"
                && p.SubscriptionId != null
                && (p.ProviderReference == orderId
                    || (p.ProviderReference != null && p.ProviderReference.StartsWith("paypal:" + orderId + ":"))),
                cancellationToken);
        if (payment?.Subscription is null) return NotFound(new { error = "PayPal order was not found." });

        var checkout = await db.Set<SubscriptionCheckout>().SingleOrDefaultAsync(
            c => c.SubscriptionId == payment.SubscriptionId && c.CheckoutId == checkoutId,
            cancellationToken);
        if (checkout is null) return NotFound(new { error = "Checkout was not found." });

        if (payment.PaymentStatus == "paid")
            return Json(new { redirectUrl = Url.Action(nameof(PlanConfirmation), new { id = checkout.CheckoutId, productId }) });

        try
        {
            var result = await payPal.CaptureOrderAsync(orderId, cancellationToken);
            decimal expectedPayPalAmount;
            try { expectedPayPalAmount = payPal.ConvertFromPlanCurrency(payment.Amount, payment.Currency); }
            catch (InvalidOperationException)
            {
                return StatusCode(StatusCodes.Status503ServiceUnavailable,
                    new { error = "PayPal exchange-rate configuration is missing." });
            }
            var amountMatches = result.Amount is not null && result.Amount.Value == expectedPayPalAmount;
            var currencyMatches = string.Equals(result.Currency, payPal.Currency, StringComparison.OrdinalIgnoreCase);
            if (!string.Equals(result.Status, "COMPLETED", StringComparison.OrdinalIgnoreCase)
                || string.IsNullOrWhiteSpace(result.CaptureId) || !amountMatches || !currencyMatches)
            {
                return BadRequest(new { error = "PayPal did not confirm the expected amount. Premium was not activated." });
            }

            await using var transaction = await Commerce.Lock(db);
            await db.Entry(payment).ReloadAsync(cancellationToken);
            if (payment.PaymentStatus == "paid")
                return Json(new { redirectUrl = Url.Action(nameof(PlanConfirmation), new { id = checkout.CheckoutId, productId }) });
            if (payment.PaymentStatus != "pending")
                return Conflict(new { error = "This payment is no longer awaiting confirmation." });
            payment.PaymentStatus = "paid";
            payment.PaidAt = DateTime.UtcNow;
            payment.ProviderReference = $"paypal:{orderId}:{result.CaptureId}";
            payment.Subscription.Status = "active";
            payment.Subscription.PricePaid = payment.Amount;
            await PaymentInvoices.QueueNotificationAsync(db, payment, UserId, cancellationToken);
            await StockMind.Services.AdminNotifications.QueueAsync(db, "AI subscription payment received",
                $"PayPal confirmed a {payment.Amount:N2} {payment.Currency} subscription payment for {checkout.StoreName ?? payment.Subscription.SellerId.ToString()}.",
                "subscription-payment", cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Json(new { redirectUrl = Url.Action(nameof(PlanConfirmation), new { id = checkout.CheckoutId, productId }) });
        }
        catch (HttpRequestException)
        {
            return StatusCode(StatusCodes.Status502BadGateway,
                new { error = "PayPal could not confirm the payment. Please try again shortly." });
        }
        catch (InvalidOperationException)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { error = "PayPal is not configured yet." });
        }
    }

    [HttpGet]
    public async Task<IActionResult> CliqPaymentStatus(long id, CancellationToken cancellationToken)
    {
        if (!joPacc.SandboxEnabled) return NotFound();
        var payment = await db.Payments.AsNoTracking().SingleOrDefaultAsync(p => p.PaymentId == id
            && p.UserId == UserId && p.PaymentMethod == "jopacc-cliq" && p.SubscriptionId != null,
            cancellationToken);
        if (payment is null) return NotFound();
        if (string.IsNullOrWhiteSpace(payment.ProviderReference))
            return Conflict(new { error = "The Sandbox has not returned a payment reference yet." });

        try
        {
            var status = await joPacc.GetStatusAsync(payment.ProviderReference, cancellationToken);
            return Json(new
            {
                paymentStatus = payment.PaymentStatus,
                gatewayStatus = status,
                settlementVerified = false,
                message = "Sandbox status is informational only; it does not verify settlement or activate Premium."
            });
        }
        catch (HttpRequestException)
        {
            return StatusCode(StatusCodes.Status502BadGateway,
                new { error = "Could not retrieve the JoPACC Sandbox status. Try again shortly." });
        }
        catch (JsonException)
        {
            return StatusCode(StatusCodes.Status502BadGateway,
                new { error = "The JoPACC Sandbox returned an unreadable response." });
        }
    }

    [HttpGet]
    public async Task<IActionResult> PlanConfirmation(Guid id, long? productId)
    {
        var checkout = await db.Set<SubscriptionCheckout>().AsNoTracking().Include(c => c.Subscription.Plan)
            .Include(c => c.Subscription.Payments)
            .SingleOrDefaultAsync(c => c.CheckoutId == id && c.Subscription.Seller.UserId == UserId);
        if (checkout is null) return NotFound();
        ViewBag.ProductId = productId;
        ViewBag.CanRecommend = await SellerSubscriptions.CanUseAi(db, checkout.Subscription.SellerId, environment.IsDevelopment());
        ViewBag.JoPaccSandboxAvailable = joPacc.SandboxEnabled;
        return View(checkout);
    }

    [HttpPost]
    public IActionResult RequestPlan(int id) => RedirectToAction(nameof(PlanCheckout), new { id });

    private IActionResult ShowCheckout(SubscriptionCheckoutForm form, IReadOnlyList<SubscriptionPlan> plans,
        string? paypalOrderId = null)
    {
        ViewBag.Plans = plans;
        ViewBag.Demo = environment.IsDevelopment();
        ViewBag.JoPaccSandboxAvailable = joPacc.SandboxEnabled;
        ViewBag.PayPalAvailable = payPal.IsConfigured;
        ViewBag.PayPalClientId = payPal.ClientId;
        ViewBag.PayPalCurrency = payPal.Currency;
        ViewBag.PayPalOrderId = paypalOrderId;
        if (form.PaymentMethod is not ("demo" or "manual" or "jopacc-cliq" or "paypal"))
            form.PaymentMethod = environment.IsDevelopment() ? "demo" : "manual";
        if (!environment.IsDevelopment() && form.PaymentMethod == "demo") form.PaymentMethod = "manual";
        if (!joPacc.SandboxEnabled && form.PaymentMethod == "jopacc-cliq")
            form.PaymentMethod = environment.IsDevelopment() ? "demo" : "manual";
        if (!payPal.IsConfigured && form.PaymentMethod == "paypal")
            form.PaymentMethod = environment.IsDevelopment() ? "demo" : "manual";
        return View("PlanCheckout", form);
    }

    private async Task<IActionResult> InitiateCliq(Payment payment, SubscriptionPlan plan,
        SubscriptionCheckoutForm form, IReadOnlyList<SubscriptionPlan> plans, CancellationToken cancellationToken)
    {
        try
        {
            var result = await joPacc.InitiateAsync(plan.Price, plan.DurationMonths, form.CheckoutId, cancellationToken);
            if (db.Entry(payment).State == EntityState.Detached) db.Payments.Attach(payment);
            payment.ProviderReference = result.MessageId;
            await db.SaveChangesAsync(cancellationToken);
            return RedirectToAction(nameof(PlanConfirmation), new { id = form.CheckoutId, productId = form.ProductId });
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException)
        {
            // No reference means the Sandbox did not give us a request that can
            // be checked later. Mark this attempt as failed so the seller can
            // choose a plan and try again instead of remaining blocked forever.
            var failedAttempt = await db.Payments.Include(p => p.Subscription)
                .SingleOrDefaultAsync(p => p.PaymentId == payment.PaymentId, cancellationToken);
            if (failedAttempt is { PaymentStatus: "pending", PaymentMethod: "jopacc-cliq" }
                && string.IsNullOrWhiteSpace(failedAttempt.ProviderReference))
            {
                failedAttempt.PaymentStatus = "failed";
                if (failedAttempt.Subscription?.Status == "scheduled")
                    failedAttempt.Subscription.Status = "cancelled";
                await db.SaveChangesAsync(cancellationToken);
            }
            ModelState.AddModelError("", ex.Message);
            return ShowCheckout(form, plans);
        }
    }

    private async Task<IActionResult> InitiatePayPal(Payment payment, SubscriptionPlan plan,
        SubscriptionCheckoutForm form, IReadOnlyList<SubscriptionPlan> plans, CancellationToken cancellationToken)
    {
        try
        {
            var paypalAmount = payPal.ConvertFromPlanCurrency(plan.Price, plan.Currency);
            var orderId = await payPal.CreateOrderAsync(form.CheckoutId, paypalAmount, payPal.Currency,
                $"Stock Mind Premium - {plan.DurationMonths} month(s)", cancellationToken);
            if (db.Entry(payment).State == EntityState.Detached) db.Payments.Attach(payment);
            payment.ProviderReference = orderId;
            await db.SaveChangesAsync(cancellationToken);
            return ShowCheckout(form, plans, orderId);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException)
        {
            var failedAttempt = await db.Payments.Include(p => p.Subscription)
                .SingleOrDefaultAsync(p => p.PaymentId == payment.PaymentId, cancellationToken);
            if (failedAttempt is { PaymentStatus: "pending", PaymentMethod: "paypal" }
                && string.IsNullOrWhiteSpace(failedAttempt.ProviderReference))
            {
                failedAttempt.PaymentStatus = "failed";
                if (failedAttempt.Subscription?.Status == "scheduled")
                    failedAttempt.Subscription.Status = "cancelled";
                await db.SaveChangesAsync(cancellationToken);
            }
            ModelState.AddModelError("", ex.Message);
            return ShowCheckout(form, plans);
        }
    }
}
