using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using System.Net.Mail;
using StockMind.Data;
using StockMind.Models.Database;
using StockMind.Services;
using StockMind.Security;

namespace StockMind.Controllers;

[Authorize(Roles = "admin")]
public sealed class AdminController(
    StockMindDb db,
    CommissionAccountingService accounting,
    BusinessCalendar calendar,
    IConfiguration configuration,
    IWebHostEnvironment environment,
    IDataProtectionProvider dataProtection,
    IPasswordResetEmailSender emailSender) : StockController
{
    private readonly IDataProtector emailSecretProtector = dataProtection.CreateProtector("StockMind.Admin.EmailDelivery.SmtpPassword.v1");

    public async Task<IActionResult> Index()
    {
        var pending = db.Products.AsNoTracking().Where(p => p.ApprovalStatus == "pending" && p.Status != "archived");
        var feedback = db.SiteFeedbacks.AsNoTracking().Where(f => f.ApprovalStatus == "pending");
        var now = DateTime.UtcNow;
        var month = calendar.MonthStart(now);
        var ledgerTotals = await db.MarketplaceCommissionEntries.AsNoTracking().GroupBy(_ => 1).Select(g => new
        {
            Sold = g.Sum(x => x.Quantity), Orders = g.Where(x => x.OrderId != null).Select(x => x.OrderId).Distinct().Count(),
            Gross = g.Sum(x => x.GrossProductSales), Net = g.Sum(x => x.NetProductSales),
            Commission = g.Sum(x => x.CommissionAmount), Earnings = g.Sum(x => x.SellerEarnings)
        }).SingleOrDefaultAsync();
        var currentMonthCommission = await db.MarketplaceCommissionEntries.AsNoTracking().Where(x => x.SettlementMonth == month)
            .SumAsync(x => (decimal?)x.CommissionAmount) ?? 0;
        var paidSubs = db.Payments.AsNoTracking().Where(p => p.SubscriptionId != null && p.PaymentStatus == "paid"
            && p.PaymentMethod != "demo" && p.Amount > 0);
        var activeSubscriptions = db.Subscriptions.AsNoTracking().Where(s => s.Status == "active" && s.EndAt > now);
        var activeCount = await activeSubscriptions.CountAsync();
        var paidSubscriptionCount = await activeSubscriptions.CountAsync(s => s.Plan.Price > 0 && !s.Payments.Any(p => p.PaymentMethod == "demo"));
        var subscriptionRevenue = await paidSubs.SumAsync(p => (decimal?)p.Amount) ?? 0;
        var statements = await db.MonthlyFinancialStatements.AsNoTracking().Select(x => new { x.StatementMonth, x.OutstandingAmount }).ToListAsync();
        var collected = await db.SettlementReceipts.AsNoTracking().Where(x => x.ReceiptStatus == "Confirmed").SumAsync(x => (decimal?)x.Amount) ?? 0;
        var unreadMessages = await db.SellerConversationMessages.AsNoTracking().CountAsync(x => x.SenderRole == "seller" && x.ReadByAdminAt == null);
        var roles = await db.Users.AsNoTracking().GroupBy(x => x.Role.RoleName).Select(g => new { Role = g.Key, Count = g.Count() }).ToListAsync();
        var users = roles.Sum(x => x.Count);
        var sellers = roles.FirstOrDefault(x => x.Role == "seller")?.Count ?? 0;
        var buyers = roles.FirstOrDefault(x => x.Role == "buyer")?.Count ?? 0;
        var inventory = await db.Products.AsNoTracking().Where(x => x.Status != "archived").SumAsync(x => (int?)(x.Inventory == null ? 0 : x.Inventory.AvailableQuantity)) ?? 0;
        var orderStatuses = await db.Orders.AsNoTracking().GroupBy(x => x.OrderStatus).Select(g => new { Status = g.Key, Count = g.Count() }).ToListAsync();
        var finance = new Models.AdminFinancialSnapshot(users, sellers, buyers,
            await db.SellerProfiles.CountAsync(), await db.SellerProfiles.CountAsync(x => x.VerificationStatus == "approved"),
            await db.SellerProfiles.CountAsync(x => x.VerificationStatus == "pending"),
            await db.Products.CountAsync(x => x.Status != "archived"), await db.Products.CountAsync(x => x.Status == "active" && x.ApprovalStatus == "approved"),
            inventory, ledgerTotals?.Sold ?? 0, ledgerTotals?.Orders ?? 0,
            orderStatuses.Where(x => x.Status is "pending" or "processing").Sum(x => x.Count),
            orderStatuses.Where(x => x.Status is "delivered" or "completed").Sum(x => x.Count),
            orderStatuses.Where(x => x.Status == "cancelled").Sum(x => x.Count),
            ledgerTotals?.Gross ?? 0, ledgerTotals?.Net ?? 0, ledgerTotals?.Commission ?? 0,
            currentMonthCommission, statements.Sum(x => x.OutstandingAmount), collected, ledgerTotals?.Earnings ?? 0, subscriptionRevenue,
            activeCount, Math.Max(0, activeCount - paidSubscriptionCount), paidSubscriptionCount,
            await db.Subscriptions.CountAsync(x => x.EndAt <= now || x.Status == "expired"),
            (ledgerTotals?.Commission ?? 0) + subscriptionRevenue, collected + subscriptionRevenue, unreadMessages);
        return View("~/Views/Preview/admin/dashboard/dashboard.cshtml", new Models.AdminDashboard(
            await pending.CountAsync(),
            await db.Products.CountAsync(p => p.ApprovalStatus == "approved" && p.Status != "archived"),
            await feedback.CountAsync(),
            await db.Orders.CountAsync(),
            await pending.Include(p => p.Category).Include(p => p.Seller).OrderByDescending(p => p.SubmittedAt).Take(5).ToListAsync(),
            await feedback.OrderByDescending(f => f.SubmittedAt).Take(4).ToListAsync(),
            await db.Orders.AsNoTracking().OrderByDescending(o => o.CreatedAt).Take(5).ToListAsync(), finance));
    }

    public async Task<IActionResult> Sellers() => View("~/Views/Preview/admin/sellers/sellers.cshtml", await db.SellerProfiles.Include(s => s.User).Include(s => s.Products).Include(s => s.OrderItems).ThenInclude(item => item.Order).AsSplitQuery()
        .OrderBy(s => s.VerificationStatus == "pending" ? 0 : 1).ThenByDescending(s => s.CreatedAt).Take(200).ToListAsync());

    public async Task<IActionResult> Products(string? q, string approval = "all")
    {
        await LoadModerationTotals();
        ViewBag.Query = q;
        ViewBag.Approval = Request.Query.ContainsKey("approval") ? approval : null;
        if (environment.IsDevelopment())
        {
            var demoSellers = await db.SellerProfiles.AsNoTracking()
                .Where(seller => seller.VerificationStatus == "approved" && seller.User.AccountStatus == "active")
                .OrderBy(seller => seller.StoreName).ThenBy(seller => seller.SellerId)
                .Select(seller => new SelectListItem(seller.User.FullName + " · " + seller.StoreName, seller.SellerId.ToString()))
                .ToListAsync();
            ViewBag.RecommendationDemoSellers = demoSellers;
            ViewBag.AccessoryDemoSellers = demoSellers;
        }
        var products = db.Products.Include(p => p.Seller).Include(p => p.Category).Include(p => p.Listings)
            .Where(p => p.Status != "archived");
        if (!string.IsNullOrWhiteSpace(q))
            products = products.Where(p => p.ProductName.Contains(q) || p.Seller.StoreName.Contains(q) || p.Category.CategoryName.Contains(q));
        if (approval is "pending" or "approved" or "rejected")
            products = products.Where(p => p.ApprovalStatus == approval);
        ViewBag.Feedback = await db.SiteFeedbacks.AsNoTracking().OrderByDescending(row => row.SubmittedAt).Take(100).ToListAsync();
        ViewBag.Reviews = await db.Reviews.AsNoTracking().Include(row => row.OrderItem).OrderByDescending(row => row.CreatedAt).Take(100).ToListAsync();
        return View("~/Views/Preview/admin/products/products.cshtml",
            await products.OrderBy(p => p.ApprovalStatus != "pending").ThenByDescending(p => p.CreatedAt).Take(200).ToListAsync());
    }

    private async Task LoadModerationTotals()
    {
        ViewBag.PendingProducts = await db.Products.CountAsync(p => p.Status != "archived" && p.ApprovalStatus == "pending");
        ViewBag.ApprovedProducts = await db.Products.CountAsync(p => p.Status != "archived" && p.ApprovalStatus == "approved");
        ViewBag.PendingFeedback = await db.SiteFeedbacks.CountAsync(f => f.ApprovalStatus == "pending");
        ViewBag.PublicFeedback = await db.SiteFeedbacks.CountAsync(f => f.ApprovalStatus == "approved");
    }

    [HttpPost]
    public async Task<IActionResult> Moderate(long id, bool approve, string? reason)
    {
        if (reason?.Length > 1000 || (!approve && string.IsNullOrWhiteSpace(reason))) return BadRequest();
        await using var transaction = await Commerce.Lock(db);
        var product = await db.Products.Include(p => p.Seller).Include(p => p.Listings)
            .SingleOrDefaultAsync(p => p.ProductId == id && p.Status != "archived");
        if (product is null) return NotFound();
        if (approve && product.Seller.VerificationStatus != "approved")
            return Notice("seller-pending", "Admin", nameof(Products));
        ApplyProductModeration(product, approve, reason);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return RedirectToAction(nameof(Products));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateRecommendationDemo(long sellerId, CancellationToken cancellationToken)
    {
        if (!environment.IsDevelopment()) return NotFound();
        if (sellerId <= 0) return BadRequest();
        var count = await RecommendationDemo.CreateAsync(db, sellerId,
            product => ApplyProductModeration(product, true, "Approved for the local Recommendations demo."),
            cancellationToken);
        TempData["RecommendationDemoResult"] = count switch
        {
            null => "An active, verified seller and an active category are required.",
            0 => "The selected store already has its demo catalog.",
            _ => $"Approved {count} demo products and added sample sales and bundle ideas."
        };
        return RedirectToAction(nameof(Products), new { approval = "approved" });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateAccessoryDemo(long sellerId, CancellationToken cancellationToken)
    {
        if (!environment.IsDevelopment()) return NotFound();
        if (sellerId <= 0) return BadRequest();
        var count = await AccessoryDemoCatalog.CreateAsync(db, sellerId,
            product => ApplyProductModeration(product, true, "Approved for the local accessory marketplace demo."),
            cancellationToken);
        TempData["AccessoryDemoResult"] = count switch
        {
            null => "An active, verified seller and an active Accessories category are required.",
            0 => "This store already has the accessory demo catalog.",
            _ => $"Approved {count} accessory demo products. They are now visible in the public Marketplace."
        };
        return RedirectToAction(nameof(Products), new { approval = "approved" });
    }

    private void ApplyProductModeration(Product product, bool approve, string? reason)
    {
        product.ApprovalStatus = approve ? "approved" : "rejected";
        product.Status = approve ? "active" : "inactive";
        product.ReviewedAt = DateTime.UtcNow;
        product.ReviewedByUserId = UserId;
        product.RejectionReason = approve ? null : reason;
        var latest = product.Listings.MaxBy(l => l.ListingId);
        foreach (var listing in product.Listings)
        {
            listing.Status = approve && listing == latest ? "active" : "paused";
            if (listing.Status == "active") listing.PublishedAt = DateTime.UtcNow;
        }
        db.ModerationActions.Add(new() { ModeratorUserId = UserId, ProductId = product.ProductId, Reason = reason, ActionType = approve ? "approve" : "reject" });
        var notificationBody = approve || string.IsNullOrWhiteSpace(reason) ? $"{product.ProductName}: {product.ApprovalStatus}"
            : $"{product.ProductName}: rejected · {reason.Trim()}";
        db.Notifications.Add(new() { UserId = product.Seller.UserId, Title = "Product review",
            Body = notificationBody.Length > 1000 ? notificationBody[..1000] : notificationBody, NotificationType = "product" });
    }

    public async Task<IActionResult> Users() => View("~/Views/Preview/admin/users/users.cshtml", await db.Users.Include(u => u.Role).Include(u => u.SellerProfile)
        .OrderByDescending(u => u.CreatedAt).Take(200).ToListAsync());

    [HttpPost]
    public async Task<IActionResult> UserStatus(long id, bool active)
    {
        var member = await db.Users.SingleOrDefaultAsync(u => u.UserId == id && u.Role.RoleName != "admin");
        if (member is null) return NotFound();
        member.AccountStatus = active ? "active" : "suspended";
        member.UpdatedAt = DateTime.UtcNow;
        db.AuditLogs.Add(new() { ActorUserId = UserId, EntityId = id.ToString(), EntityName = "Users", ActionName = member.AccountStatus });
        await db.SaveChangesAsync();
        return RedirectToAction(nameof(Users));
    }

    [HttpPost]
    public async Task<IActionResult> Verify(long id, bool approve, bool returnToSellers = false)
    {
        await using var transaction = await Commerce.Lock(db);
        var seller = await db.SellerProfiles.FindAsync(id);
        if (seller is null) return NotFound();
        var nextStatus = approve ? "approved" : "rejected";
        var changed = !string.Equals(seller.VerificationStatus, nextStatus, StringComparison.OrdinalIgnoreCase);
        seller.VerificationStatus = nextStatus;
        if (changed)
        {
            db.Notifications.Add(new() { UserId = seller.UserId, Title = "Store verification",
                Body = $"Your store verification is {nextStatus}.", NotificationType = "seller" });
            db.AuditLogs.Add(new() { ActorUserId = UserId, EntityName = "SellerProfile", EntityId = id.ToString(),
                ActionName = approve ? "seller-approved" : "seller-rejected", CreatedAt = DateTime.UtcNow });
        }
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return RedirectToAction(returnToSellers ? nameof(Sellers) : nameof(Users), new { notice = approve ? "seller-approved" : "seller-rejected" });
    }

    [HttpGet]
    public async Task<IActionResult> Messages(string? q, string state = "open")
    {
        var query = db.SupportTickets.AsNoTracking().Include(ticket => ticket.User).AsQueryable();
        if (state is "open" or "closed") query = query.Where(ticket => ticket.TicketStatus == state);
        else state = "all";
        if (!string.IsNullOrWhiteSpace(q))
        {
            var search = q.Trim();
            query = query.Where(ticket => ticket.Subject.Contains(search) || ticket.Message.Contains(search)
                || ticket.GuestEmail != null && ticket.GuestEmail.Contains(search)
                || ticket.User != null && (ticket.User.Email.Contains(search) || ticket.User.FullName.Contains(search)));
        }
        ViewBag.Query = q?.Trim();
        ViewBag.State = state;
        var tickets = await query
            .OrderBy(ticket => ticket.TicketStatus != "open").ThenByDescending(ticket => ticket.CreatedAt)
            .Take(100).ToListAsync();
        return View("~/Views/Preview/admin/messages/messages.cshtml", tickets);
    }

    public async Task<IActionResult> Support()
    {
        await LoadModerationTotals();
        ViewBag.Feedback = await db.SiteFeedbacks.OrderBy(f => f.ApprovalStatus != "pending").ThenByDescending(f => f.SubmittedAt).Take(100).ToListAsync();
        ViewBag.Reviews = await db.Reviews.Include(r => r.OrderItem).OrderBy(r => r.ApprovalStatus != "pending")
            .ThenByDescending(r => r.CreatedAt).Take(100).ToListAsync();
        return View(await db.SupportTickets.OrderBy(t => t.TicketStatus != "open").ThenByDescending(t => t.CreatedAt).Take(100).ToListAsync());
    }

    [HttpPost]
    public async Task<IActionResult> Close(long id, bool fromInbox = false)
    {
        var ticket = await db.SupportTickets.FindAsync(id);
        if (ticket is null) return NotFound();
        ticket.TicketStatus = "closed";
        ticket.AssignedAdminId = UserId;
        await db.SaveChangesAsync();
        return RedirectToAction(fromInbox ? nameof(Messages) : nameof(Support));
    }

    [HttpPost]
    public async Task<IActionResult> ModerateFeedback(long id, bool approve, bool review, bool fromProducts = false)
    {
        if (review)
        {
            var row = await db.Reviews.FindAsync(id);
            if (row is null) return NotFound();
            row.ApprovalStatus = approve ? "approved" : "rejected";
            row.ReviewedAt = DateTime.UtcNow;
            row.ReviewedByUserId = UserId;
        }
        else
        {
            var row = await db.SiteFeedbacks.FindAsync(id);
            if (row is null) return NotFound();
            row.ApprovalStatus = approve ? "approved" : "rejected";
            row.ReviewedAt = DateTime.UtcNow;
            row.ReviewedByUserId = UserId;
        }
        db.ModerationActions.Add(new() { ModeratorUserId = UserId,
            ReviewId = review ? id : null, FeedbackId = review ? null : id, ActionType = approve ? "approve" : "reject" });
        await db.SaveChangesAsync();
        return fromProducts ? Redirect("/Admin/Products#feedback") : RedirectToAction(nameof(Support));
    }

    [HttpPost]
    public async Task<IActionResult> Ship(long id, string? tracking)
    {
        if (tracking?.Length > 100) return BadRequest();
        await using var transaction = await Commerce.Lock(db);
        var shipment = await db.Shipments.Include(s => s.Order.Shipments).ThenInclude(s => s.ShipmentEvents)
            .SingleOrDefaultAsync(s => s.ShipmentId == id);
        if (shipment is null) return NotFound();
        var now = DateTime.UtcNow;
        if (shipment.ShipmentStatus == "processing")
        {
            if (shipment.Order.EstimatedDeliveryAt is null)
                return RedirectToAction("Details", "Orders", new { id = shipment.OrderId, notice = "delivery-schedule-required" });
            shipment.ShipmentStatus = "shipped";
            shipment.ShippedAt = now;
            shipment.TrackingNumber = tracking;
        }
        else if (shipment.ShipmentStatus == "shipped")
        {
            shipment.ShipmentStatus = "delivered";
            shipment.DeliveredAt = now;
        }
        else return RedirectToAction("Details", "Orders", new { id = shipment.OrderId });

        var order = shipment.Order;
        order.OrderStatus = order.Shipments.All(s => s.ShipmentStatus == "delivered") ? "delivered"
            : order.Shipments.Any(s => s.ShipmentStatus == "processing") ? "processing" : "shipped";
        shipment.ShipmentEvents.Add(new() { Status = shipment.ShipmentStatus,
            EventDescription = shipment.ShipmentStatus == "shipped" ? "Shipment dispatched"
                : TestDelivery.IsScheduled(order) ? TestDelivery.Completed : "Shipment delivered", OccurredAt = now });
        if (order.BuyerId is long buyerId && !await db.UserPreferences.AnyAsync(p => p.UserId == buyerId && !p.ShippingNotifications))
            db.Notifications.Add(new() { UserId = buyerId, Title = "Shipment update",
                Body = $"Order {order.OrderNumber}: shipment {shipment.ShipmentStatus}.", NotificationType = "shipping" });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return RedirectToAction("Details", "Orders", new
        {
            id = shipment.OrderId,
            notice = shipment.ShipmentStatus == "shipped" ? "shipment-shipped" : "shipment-delivered"
        });
    }

    [HttpPost]
    public async Task<IActionResult> ScheduleDelivery(long orderId, [Microsoft.AspNetCore.Mvc.ModelBinding.BindRequired] int estimatedDays)
    {
        var isTest = environment.IsDevelopment() && estimatedDays == 0;
        if (!ModelState.IsValid || (!isTest && estimatedDays is < 1 or > 5))
            return RedirectToAction("Details", "Orders", new { id = orderId, notice = "delivery-schedule-invalid" });

        await using var transaction = await Commerce.Lock(db);
        var order = await db.Orders.Include(o => o.Shipments).ThenInclude(s => s.ShipmentEvents)
            .SingleOrDefaultAsync(o => o.OrderId == orderId);
        if (order is null) return NotFound();
        if (order.OrderStatus != "processing" || !order.Shipments.Any(s => s.ShipmentStatus == "processing"))
            return RedirectToAction("Details", "Orders", new { id = orderId, notice = "delivery-schedule-closed" });

        var now = DateTime.UtcNow;
        var alreadyTest = TestDelivery.IsScheduled(order);
        if (order.EstimatedDeliveryAt > now && (isTest ? alreadyTest : !alreadyTest && order.EstimatedDeliveryDays == estimatedDays))
            return RedirectToAction("Details", "Orders", new { id = orderId, notice = "delivery-scheduled" });

        var wasScheduled = order.EstimatedDeliveryAt is not null;
        var scheduledAt = isTest
            ? new DateTime(now.Ticks - now.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc)
            : now;
        var localDelivery = isTest ? calendar.ToLocal(scheduledAt.AddMinutes(1)) : calendar.ToLocal(now).AddDays(estimatedDays);
        var duration = isTest ? "1 minute (test)" : estimatedDays == 1 ? "1 day" : $"{estimatedDays} days";
        // Keep the existing day constraint while the test event identifies the one-minute estimate.
        order.EstimatedDeliveryDays = isTest ? 1 : estimatedDays;
        order.EstimatedDeliveryAt = isTest ? scheduledAt.AddMinutes(1) : calendar.ToUtc(localDelivery);
        var description = isTest ? TestDelivery.Scheduled
            : $"Estimated delivery {(wasScheduled ? "updated" : "scheduled")} for {localDelivery:ddd, dd MMM yyyy} (within {duration}).";
        foreach (var shipment in order.Shipments.Where(s => s.ShipmentStatus == "processing"))
        {
            shipment.ShipmentEvents.Add(new() { Status = "processing", EventDescription = description, OccurredAt = scheduledAt });
        }
        if (!isTest && order.BuyerId is long buyerId
            && !await db.UserPreferences.AnyAsync(p => p.UserId == buyerId && !p.ShippingNotifications))
        {
            db.Notifications.Add(new() { UserId = buyerId, Title = wasScheduled ? "Delivery estimate updated" : "Delivery estimate confirmed",
                Body = $"Order {order.OrderNumber}: estimated delivery by {localDelivery:ddd, dd MMM yyyy} (within {duration}).",
                NotificationType = "shipping" });
        }

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return RedirectToAction("Details", "Orders", new { id = orderId, notice = "delivery-scheduled" });
    }

    [HttpPost]
    public async Task<IActionResult> ConfirmCash(long id)
    {
        await using var transaction = await Commerce.Lock(db);
        var payment = await db.Payments.Include(p => p.Order).SingleOrDefaultAsync(p => p.PaymentId == id
            && p.OrderId != null && p.Order!.OrderStatus == "delivered" && p.PaymentMethod == "cash_on_delivery");
        if (payment is null) return NotFound();
        if (payment.PaymentStatus == "pending")
        {
            payment.PaymentStatus = "paid";
            payment.PaidAt = DateTime.UtcNow;
        }
        await PaymentInvoices.QueueNotificationAsync(db, payment, payment.Order!.BuyerId);
        await db.SaveChangesAsync();
        await accounting.RecordPaidOrderInCurrentTransactionAsync(payment.OrderId!.Value);
        await transaction.CommitAsync();
        return RedirectToAction("Details", "Orders", new { id = payment.OrderId, notice = "cash-confirmed" });
    }

    public async Task<IActionResult> Subscriptions() => View(await db.Payments.Include(p => p.Subscription!.Plan)
        .Include(p => p.Subscription!.Seller).Where(p => p.SubscriptionId != null)
        .OrderByDescending(p => p.CreatedAt).Take(100).ToListAsync());

    [HttpPost]
    public async Task<IActionResult> ConfirmSubscription(long id)
    {
        await using var transaction = await Commerce.Lock(db);
        var payment = await db.Payments.Include(p => p.Subscription!.Plan)
            .SingleOrDefaultAsync(p => p.PaymentId == id && p.SubscriptionId != null && p.PaymentStatus == "pending"
                && p.PaymentMethod == "manual");
        if (payment?.Subscription is not { Status: "scheduled" } subscription) return NotFound();
        var now = DateTime.UtcNow;
        var end = await db.Subscriptions.Where(s => s.SellerId == subscription.SellerId && s.SubscriptionId != subscription.SubscriptionId
            && s.Status == "active" && s.EndAt > now && s.Plan.Price > 0
            && !s.Payments.Any(p => p.PaymentMethod == "demo")).MaxAsync(s => (DateTime?)s.EndAt);
        subscription.StartAt = end ?? now;
        subscription.EndAt = subscription.StartAt.AddMonths(subscription.Plan.DurationMonths);
        subscription.PricePaid = payment.Amount;
        subscription.Status = "active";
        payment.PaymentStatus = "paid";
        payment.PaidAt = now;
        await PaymentInvoices.QueueNotificationAsync(db, payment, payment.UserId);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return RedirectToAction(nameof(Subscriptions));
    }

    public async Task<IActionResult> Settings()
    {
        ViewBag.EmailDelivery = await LoadEmailDeliverySettings();
        ViewBag.EmailSettingsStatus = TempData["EmailSettingsStatus"];
        ViewBag.EmailSettingsError = TempData["EmailSettingsError"]
            ?? await emailSender.GetConfigurationIssueAsync(HttpContext.RequestAborted);
        return View(await db.SiteSettings.Where(setting => !setting.SettingKey.StartsWith("email.smtp."))
            .OrderBy(setting => setting.SettingKey).ToListAsync());
    }

    [HttpPost, EnableRateLimiting("account"), RequestSizeLimit(65536)]
    public async Task<IActionResult> ImportGoogleClient(IFormFile? clientFile, CancellationToken cancellationToken)
    {
        if (!LocalGoogleClient.CanImport(HttpContext, environment, configuration)) return Forbid();
        var error = await LocalGoogleClient.ImportAsync(clientFile, LocalGoogleClient.Callback(Request), cancellationToken);
        TempData[error is null ? "GoogleSetupStatus" : "GoogleSetupError"] = error ??
            "Web client saved. Stop and restart Stock Mind in Visual Studio to activate Google sign-in.";
        return RedirectToAction(nameof(Settings), null, "google-setup-title");
    }

    [HttpPost]
    public async Task<IActionResult> SaveEmailDeliverySettings(Models.AdminEmailDeliverySettingsForm form)
    {
        var host = SmtpPasswordResetEmailSender.ResolveHost(form.Host, form.FromEmail, form.Username);
        if (host is not null)
        {
            form.Host = host;
            ModelState.Remove(nameof(form.Host));
        }
        var gmail = SmtpPasswordResetEmailSender.IsGmailHost(host);
        if (gmail)
        {
            form.EnableSsl = true;
            if (string.IsNullOrWhiteSpace(form.Username)) form.Username = form.FromEmail?.Trim();
            if (form.Port is not (465 or 587))
                ModelState.AddModelError(nameof(form.Port), "Use port 587 or 465 for Gmail.");
        }
        else if (form.Port == 465)
            ModelState.AddModelError(nameof(form.Port), "Use your provider's STARTTLS port, usually 587.");

        if (host is null && !string.IsNullOrWhiteSpace(form.Host))
            ModelState.AddModelError(nameof(form.Host), "Enter only the SMTP server hostname, without https:// or a port.");
        var password = gmail && form.Password is not null
            ? string.Concat(form.Password.Where(c => !char.IsWhiteSpace(c))) : form.Password;
        var storedPassword = await db.SiteSettings.AsNoTracking()
            .Where(setting => setting.SettingKey == "email.smtp.password.protected")
            .Select(setting => setting.SettingValue).SingleOrDefaultAsync();
        var passwordAvailable = !string.IsNullOrWhiteSpace(password)
            || !string.IsNullOrWhiteSpace(storedPassword)
            || !string.IsNullOrWhiteSpace(configuration["Smtp:Password"]);
        form.PasswordConfigured = passwordAvailable;

        if (!string.IsNullOrWhiteSpace(form.Username) && !passwordAvailable)
            ModelState.AddModelError(nameof(form.Password), gmail
                ? "Enter the Google app password for the Gmail sending account."
                : "Enter the SMTP password for the site's sending account.");

        if (!string.IsNullOrWhiteSpace(form.FromEmail) && !MailAddress.TryCreate(form.FromEmail, out _))
            ModelState.AddModelError(nameof(form.FromEmail), "Enter a valid sender email address.");

        if (!ModelState.IsValid)
        {
            ViewBag.EmailDelivery = form;
            ViewBag.EmailSettingsStatus = null;
            return View("Settings", await db.SiteSettings.Where(setting => !setting.SettingKey.StartsWith("email.smtp."))
                .OrderBy(setting => setting.SettingKey).ToListAsync());
        }

        var values = new Dictionary<string, string?>
        {
            ["email.smtp.host"] = form.Host.Trim(),
            ["email.smtp.port"] = form.Port.ToString(),
            ["email.smtp.from"] = form.FromEmail?.Trim(),
            ["email.smtp.username"] = form.Username?.Trim(),
            ["email.smtp.ssl"] = form.EnableSsl ? "true" : "false"
        };
        if (!string.IsNullOrWhiteSpace(password))
            values["email.smtp.password.protected"] = emailSecretProtector.Protect(password);

        foreach (var (key, value) in values)
        {
            var setting = await db.SiteSettings.FindAsync(key);
            if (setting is null)
                db.SiteSettings.Add(new() { SettingKey = key, SettingValue = value, UpdatedByUserId = UserId, UpdatedAt = DateTime.UtcNow });
            else
            {
                setting.SettingValue = value;
                setting.UpdatedByUserId = UserId;
                setting.UpdatedAt = DateTime.UtcNow;
            }
        }

        db.AuditLogs.Add(new() { ActorUserId = UserId, EntityName = "SiteSettings", EntityId = "email.smtp", ActionName = "email-delivery-configured" });
        await db.SaveChangesAsync();
        TempData["EmailSettingsStatus"] = "Email settings saved. Use Test connection to verify the server sign-in.";
        return RedirectToAction(nameof(Settings), null, "email-delivery-title");
    }

    [HttpPost, EnableRateLimiting("account")]
    public async Task<IActionResult> TestEmailDelivery(CancellationToken cancellationToken)
    {
        if (await emailSender.GetConfigurationIssueAsync(cancellationToken) is { } issue)
        {
            TempData["EmailSettingsError"] = issue;
            return RedirectToAction(nameof(Settings), null, "email-delivery-title");
        }

        try
        {
            await emailSender.SendTestAsync(cancellationToken);
            TempData["EmailSettingsStatus"] = "The mail server accepted the test message. Check the sender inbox and spam folder.";
        }
        catch (SmtpException ex)
        {
            TempData["EmailSettingsError"] = SmtpPasswordResetEmailSender.DeliveryError(ex);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            TempData["EmailSettingsError"] = "The SMTP server did not respond in time. Check the host, port, and network connection.";
        }
        return RedirectToAction(nameof(Settings), null, "email-delivery-title");
    }

    [HttpPost, EnableRateLimiting("account")]
    public async Task<IActionResult> TestEmailConnection(CancellationToken cancellationToken)
    {
        var issue = await emailSender.CheckConnectionAsync(cancellationToken);
        if (issue is null)
            TempData["EmailSettingsStatus"] = "SMTP connection and sign-in succeeded. No message was sent.";
        else
            TempData["EmailSettingsError"] = issue;
        return RedirectToAction(nameof(Settings), null, "email-delivery-title");
    }

    private async Task<Models.AdminEmailDeliverySettingsForm> LoadEmailDeliverySettings()
    {
        var keys = new[] { "email.smtp.host", "email.smtp.port", "email.smtp.from", "email.smtp.username", "email.smtp.password.protected", "email.smtp.ssl" };
        var values = await db.SiteSettings.AsNoTracking().Where(setting => keys.Contains(setting.SettingKey))
            .ToDictionaryAsync(setting => setting.SettingKey, setting => setting.SettingValue);
        string? Value(string key, string configKey) => values.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value : configuration[configKey];
        return new Models.AdminEmailDeliverySettingsForm
        {
            Host = Value("email.smtp.host", "Smtp:Host") ?? "",
            Port = int.TryParse(Value("email.smtp.port", "Smtp:Port"), out var port) ? port : 587,
            FromEmail = Value("email.smtp.from", "Smtp:From") ?? "",
            Username = Value("email.smtp.username", "Smtp:Username") ?? "",
            EnableSsl = !bool.TryParse(Value("email.smtp.ssl", "Smtp:EnableSsl"), out var ssl) || ssl,
            PasswordConfigured = values.TryGetValue("email.smtp.password.protected", out var protectedPassword)
                && !string.IsNullOrWhiteSpace(protectedPassword) || !string.IsNullOrWhiteSpace(configuration["Smtp:Password"])
        };
    }

    [HttpPost]
    public async Task<IActionResult> Settings(string? key, string? value)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Length > 100 || value?.Length > 2000) return BadRequest();
        if (key.Trim().StartsWith("email.smtp.", StringComparison.OrdinalIgnoreCase)) return BadRequest();
        var setting = await db.SiteSettings.FindAsync(key);
        if (setting is null) return NotFound();
        setting.SettingValue = value;
        setting.UpdatedByUserId = UserId;
        setting.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return RedirectToAction(nameof(Settings));
    }
}





