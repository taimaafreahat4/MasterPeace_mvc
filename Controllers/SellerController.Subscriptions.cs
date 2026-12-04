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
        var history = await db.Subscriptions.AsNoTracking().Include(s => s.Plan).Include(s => s.Payments)
            .Where(s => s.SellerId == seller).OrderByDescending(s => s.EndAt).ToListAsync();
        var reports = await db.RecommendationAnalyses.AsNoTracking().Where(r => r.SellerId == seller)
            .OrderByDescending(r => r.RecommendationId)
            .Select(r => new SellerAnalysisSummary(r.RecommendationId, r.ProductName, r.SuggestedAction)).Take(20).ToListAsync();
        ViewBag.PremiumActive = await SellerSubscriptions.HasPremium(db, seller, DateTime.UtcNow, environment.IsDevelopment());
        ViewBag.Required = required;
        return View(new SellerPlans(await SellerSubscriptions.Plans(db).ToListAsync(), history,
            remaining, productId, reports));
    }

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
        if (useCliqSandbox && !joPacc.SandboxEnabled) return NotFound();
        if (!useCliqSandbox && form.PaymentMethod is not ("demo" or "manual"))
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
            await transaction.CommitAsync();
            if (useCliqSandbox && retryPayment is not null)
                return await InitiateCliq(retryPayment, plan, form, plans, cancellationToken);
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
            PaymentMethod = demo ? "demo" : useCliqSandbox ? "jopacc-cliq" : "manual",
            PaymentStatus = demo ? "paid" : "pending", PaidAt = demo ? now : null
        };
        db.Payments.Add(payment);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        if (useCliqSandbox)
            return await InitiateCliq(payment, plan, form, plans, cancellationToken);
        return RedirectToAction(nameof(PlanConfirmation), new { id = form.CheckoutId, productId = form.ProductId });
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

    private IActionResult ShowCheckout(SubscriptionCheckoutForm form, IReadOnlyList<SubscriptionPlan> plans)
    {
        ViewBag.Plans = plans;
        ViewBag.Demo = environment.IsDevelopment();
        ViewBag.JoPaccSandboxAvailable = joPacc.SandboxEnabled;
        if (form.PaymentMethod is not ("demo" or "manual" or "jopacc-cliq"))
            form.PaymentMethod = environment.IsDevelopment() ? "demo" : "manual";
        if (!environment.IsDevelopment() && form.PaymentMethod == "demo") form.PaymentMethod = "manual";
        if (!joPacc.SandboxEnabled && form.PaymentMethod == "jopacc-cliq")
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
            ModelState.AddModelError("", ex.Message);
            return ShowCheckout(form, plans);
        }
    }
}
