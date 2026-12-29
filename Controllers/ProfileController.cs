using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using StockMind.Data;
using StockMind.Models;
using StockMind.Models.Database;

namespace StockMind.Controllers;

[Authorize]
public sealed class ProfileController(StockMindDb db) : StockController
{
    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var isNotificationAction = context.ActionDescriptor.RouteValues["action"]
            is nameof(Notifications) or nameof(NotificationInbox) or nameof(UnreadNotificationCount) or nameof(Read);
        if (!isNotificationAction && User.IsInRole("seller")
            && !await db.SellerProfiles.AsNoTracking().AnyAsync(s => s.UserId == UserId && s.VerificationStatus == "approved"))
        {
            context.Result = RedirectToAction("Index", "Seller", new { notice = "seller-approval-required" });
            return;
        }
        await next();
    }

    private IQueryable<Models.Database.User> Member => db.Users.Include(u => u.SellerProfile).Include(u => u.UserPreference)
        .Where(u => u.UserId == UserId);

    public async Task<IActionResult> Index()
    {
        var member = await Member.SingleAsync();
        ViewBag.Email = member.Email;
        ViewBag.HasPhoto = await db.RegistrationProfiles.AnyAsync(p => p.UserId == UserId && p.Photo != null);
        return View(new ProfileForm
        {
            FullName = member.FullName, Phone = member.Phone, StoreName = member.SellerProfile?.StoreName,
            City = member.SellerProfile?.City, Description = member.SellerProfile?.Description,
            OrderNotifications = member.UserPreference?.OrderNotifications ?? true,
            ShippingNotifications = member.UserPreference?.ShippingNotifications ?? true,
            MarketingNotifications = member.UserPreference?.MarketingNotifications ?? false
        });
    }

    [HttpPost]
    public async Task<IActionResult> Index(ProfileForm form)
    {
        await using var transaction = await Commerce.Lock(db);
        var member = await Member.SingleAsync();
        ViewBag.Email = member.Email;
        ViewBag.HasPhoto = await db.RegistrationProfiles.AnyAsync(p => p.UserId == UserId && p.Photo != null);
        if (member.SellerProfile is not null && string.IsNullOrWhiteSpace(form.StoreName))
            ModelState.AddModelError(nameof(form.StoreName), "Enter a store name.");
        if (!ModelState.IsValid) return View(form);
        member.FullName = form.FullName;
        member.Phone = form.Phone;
        member.UpdatedAt = DateTime.UtcNow;
        if (member.SellerProfile is { } seller)
        {
            seller.StoreName = form.StoreName!;
            seller.City = form.City;
            seller.Description = form.Description;
        }
        member.UserPreference ??= new() { UserId = UserId };
        member.UserPreference.OrderNotifications = form.OrderNotifications;
        member.UserPreference.ShippingNotifications = form.ShippingNotifications;
        member.UserPreference.MarketingNotifications = form.MarketingNotifications;
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return Notice("profile-saved", "Profile");
    }

    public async Task<IActionResult> Edit()
    {
        var member = await Member.AsNoTracking().SingleAsync();
        var registration = await db.RegistrationProfiles.AsNoTracking().Where(p => p.UserId == UserId)
            .Select(p => new { p.Username, HasPhoto = p.Photo != null }).SingleOrDefaultAsync();
        var address = await db.Addresses.AsNoTracking().SingleOrDefaultAsync(a => a.UserId == UserId && a.IsDefault);
        ViewBag.Email = member.Email;
        ViewBag.HasPhoto = registration?.HasPhoto ?? false;
        return View(new PersonalDetailsForm
        {
            FullName = member.FullName, Username = registration?.Username ?? "", Phone = member.Phone,
            City = address?.City, Country = address?.Country, StreetAddress = address?.StreetAddress
        });
    }

    [HttpPost, RequestSizeLimit(1_700_000)]
    public async Task<IActionResult> Edit(PersonalDetailsForm form, CancellationToken cancellationToken)
    {
        await using var transaction = await Commerce.Lock(db);
        var member = await Member.SingleAsync();
        var registration = await db.RegistrationProfiles.SingleOrDefaultAsync(p => p.UserId == UserId);
        ViewBag.Email = member.Email;
        ViewBag.HasPhoto = registration?.Photo is not null;

        var sections = new[] { form.City, form.Country, form.StreetAddress };
        if (sections.Any(s => !string.IsNullOrWhiteSpace(s)) && sections.Any(string.IsNullOrWhiteSpace))
        {
            if (string.IsNullOrWhiteSpace(form.City)) ModelState.AddModelError(nameof(form.City), "Enter your city.");
            if (string.IsNullOrWhiteSpace(form.Country)) ModelState.AddModelError(nameof(form.Country), "Enter your country.");
            if (string.IsNullOrWhiteSpace(form.StreetAddress)) ModelState.AddModelError(nameof(form.StreetAddress), "Enter your street address.");
        }
        if (!ModelState.IsValid) return View(form);

        var username = form.Username.ToLowerInvariant();
        if (await db.RegistrationProfiles.AnyAsync(p => p.Username == username && p.UserId != UserId))
        {
            ModelState.AddModelError(nameof(form.Username), "This username is already registered.");
            return View(form);
        }
        byte[]? photo = null;
        string? photoType = null;
        if (form.Photo is { Length: > 0 } upload)
        {
            if (upload.Length <= 1_572_864)
            {
                using var stream = new MemoryStream();
                await upload.CopyToAsync(stream, cancellationToken);
                photo = stream.ToArray();
                photoType = AccountController.ImageType(photo);
            }
            if (photoType is null)
            {
                ModelState.AddModelError(nameof(form.Photo), "Choose a PNG or JPEG photo up to 1.5 MB.");
                return View(form);
            }
        }

        if (registration is null)
        {
            registration = new RegistrationProfile { User = member };
            db.RegistrationProfiles.Add(registration);
        }
        registration.Username = username;
        if (photoType is not null)
        {
            registration.Photo = photo;
            registration.PhotoType = photoType;
        }
        member.FullName = form.FullName.Trim();
        member.Phone = form.Phone;
        member.UpdatedAt = DateTime.UtcNow;
        var address = await db.Addresses.SingleOrDefaultAsync(a => a.UserId == UserId && a.IsDefault);
        if (sections.All(s => !string.IsNullOrWhiteSpace(s)))
        {
            if (address is null)
            {
                address = new Address { UserId = UserId, IsDefault = true };
                db.Addresses.Add(address);
            }
            address.RecipientName = member.FullName;
            address.Phone = member.Phone;
            address.City = form.City!.Trim();
            address.Country = form.Country!.Trim();
            address.StreetAddress = form.StreetAddress!.Trim();
        }
        else if (address is not null) db.Addresses.Remove(address);

        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateException e) when (e.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 })
        {
            ModelState.AddModelError(nameof(form.Username), "This username is already registered.");
            return View(form);
        }

        await transaction.CommitAsync(cancellationToken);
        return Notice("profile-saved", "Profile", nameof(Edit));
    }

    private IQueryable<Notification> NotificationFeed()
    {
        var feed = db.Notifications.Where(n => n.UserId == UserId);
        if (!User.IsInRole("admin")) return feed;

        var afterId = HttpContext.RequestServices.GetRequiredService<IConfiguration>()
            .GetValue<long>("AdminNotifications:AfterId");
        return feed.Where(n => n.NotificationId > afterId);
    }

    [HttpGet, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> AdminNotificationSummary(CancellationToken cancellationToken)
    {
        if (!User.IsInRole("admin")) return Forbid();
        var unread = await NotificationFeed().AsNoTracking().Where(n => !n.IsRead)
            .Select(n => new { n.NotificationId,n.NotificationType }).ToListAsync(cancellationToken);
        var counts = unread.GroupBy(n => StockMind.Services.AdminNotifications.Section(n.NotificationType))
            .ToDictionary(g => g.Key,g => g.Count());
        counts["all"] = unread.Count;
        return Json(new { unread=unread.Count, sections=counts, newestId=unread.Select(n=>n.NotificationId).DefaultIfEmpty(0).Max().ToString(System.Globalization.CultureInfo.InvariantCulture) });
    }

    [HttpPost]
    public async Task<IActionResult> ReadAdminSection(string section,CancellationToken cancellationToken)
    {
        if (!User.IsInRole("admin")) return Forbid();
        var allowed = new[] { "all","users","applications","products","orders","finance","payouts","sales","messages","feedback","deliveries","activity" };
        if (!allowed.Contains(section)) return BadRequest();
        var unread = await NotificationFeed().AsNoTracking().Where(n => !n.IsRead)
            .Select(n => new { n.NotificationId,n.NotificationType }).ToListAsync(cancellationToken);
        var ids = unread.Where(n => section == "all" || StockMind.Services.AdminNotifications.Section(n.NotificationType) == section)
            .Select(n=>n.NotificationId).ToArray();
        if (ids.Length > 0) await NotificationFeed().Where(n=>ids.Contains(n.NotificationId))
            .ExecuteUpdateAsync(n=>n.SetProperty(x=>x.IsRead,true),cancellationToken);
        return NoContent();
    }

    [HttpGet, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> UnreadNotificationCount(CancellationToken cancellationToken)
        => Json(await NotificationFeed().CountAsync(n => !n.IsRead, cancellationToken));

    [HttpGet, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> NotificationInbox(bool unreadOnly, CancellationToken cancellationToken)
    {
        await SellerSaleNotifications.SyncAsync(db, UserId, cancellationToken);
        var inbox = NotificationFeed().AsNoTracking();
        var unread = await inbox.CountAsync(n => !n.IsRead, cancellationToken);
        var notifications = await inbox.Where(n => !unreadOnly || !n.IsRead)
            .OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.NotificationId)
            .Take(15).ToListAsync(cancellationToken);
        var destinations = await NotificationDestinations(notifications, cancellationToken);

        return Json(new
        {
            unread,
            items = notifications.Select(item => new
            {
                id = item.NotificationId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                item.Title,
                message = item.Body,
                kind = item.NotificationType,
                item.IsRead,
                createdAt = DateTime.SpecifyKind(item.CreatedAt, DateTimeKind.Utc),
                href = destinations.GetValueOrDefault(item.NotificationId)
            })
        });
    }

    public async Task<IActionResult> Notifications(CancellationToken cancellationToken)
    {
        var notifications = await NotificationFeed().AsNoTracking()
            .OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.NotificationId)
            .Take(100).ToListAsync(cancellationToken);
        ViewBag.NotificationDestinations = await NotificationDestinations(notifications, cancellationToken);
        return View(notifications);
    }

    private async Task<Dictionary<long, string?>> NotificationDestinations(
        IReadOnlyCollection<Notification> notifications, CancellationToken cancellationToken)
    {
        var orderNumbers = User.IsInRole("admin")
            ? notifications.Select(notification => notification.GetAdminOrderNumber()).OfType<string>().Distinct().ToArray()
            : [];
        var orderIds = orderNumbers.Length == 0
            ? new Dictionary<string, long>(StringComparer.Ordinal)
            : await db.Orders.AsNoTracking().Where(order => orderNumbers.Contains(order.OrderNumber))
                .Select(order => new { order.OrderNumber, order.OrderId })
                .ToDictionaryAsync(order => order.OrderNumber, order => order.OrderId, StringComparer.Ordinal, cancellationToken);

        var destinations = new Dictionary<long, string?>();
        foreach (var item in notifications)
        {
            string? destination;
            if (User.IsInRole("admin"))
            {
                destination = item.NotificationType switch
                {
                    "order" when item.GetAdminOrderNumber() is string number && orderIds.TryGetValue(number, out var id)
                        => Url.Action("Details", "Orders", new { id }),
                    "order" => Url.Action("AdminList", "Orders"),
                    "seller-application" => Url.Action("Index", "AdminVerification", new { status = "submitted" }),
                    "account-registration" when item.Body.Contains("registered as seller", StringComparison.OrdinalIgnoreCase)
                        => Url.Action("Users", "Admin", new { role = "seller" }),
                    "account-registration" => Url.Action("Users", "Admin", new { role = "buyer" }),
                    "product-review" => Url.Action("Products", "Admin", new { approval = "pending" }),
                    "subscription-payment" => Url.Action("Subscriptions", "Admin"),
                    "feedback-review" => Url.Action("Support", "Admin"),
                    "contact-message" => Url.Action("Messages", "Admin"),
                    "seller-message" => Url.Action("Index", "AdminCommunication"),
                    _ when item.GetSellerConversationId() is long conversationId
                        => Url.Action("Thread", "AdminCommunication", new { id = conversationId }),
                    "delivery-receipt" when item.GetDeliveryReceiptId() is long receiptId
                        => Url.Action("Evidence", "Delivery", new { id = receiptId }),
                    "delivery-receipt" => Url.Action("Admin", "Delivery"),
                    _ when item.NotificationType?.StartsWith("admin-activity:", StringComparison.Ordinal) == true
                        => StockMind.Services.AdminNotifications.Destination(StockMind.Services.AdminNotifications.Section(item.NotificationType)),
                    _ => null
                };
            }
            else
            {
                destination = item.GetPayoutId() is Guid payoutId
                    ? Url.Action("Receipt", "SellerPayouts", new { id = payoutId })
                    : item.GetInvoicePaymentId() is long paymentId
                    ? Url.Action("Details", "Invoices", new { id = paymentId })
                    : item.GetSellerSaleOrderNumber() is string saleNumber
                    ? Url.Action("SaleDetails", "Seller", new { orderNumber = saleNumber })
                    : item.GetTrackedOrderNumber() is string orderNumber
                    ? Url.Action("Track", "Orders", new { orderNumber })
                    : null;
            }
            destinations[item.NotificationId] = destination;
        }
        return destinations;
    }

    [HttpPost]
    public async Task<IActionResult> Read(long? notificationId, bool inbox, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid) return BadRequest();
        await NotificationFeed().Where(n => !n.IsRead
                && (notificationId == null || n.NotificationId == notificationId))
            .ExecuteUpdateAsync(n => n.SetProperty(x => x.IsRead, true), cancellationToken);
        return inbox ? NoContent() : RedirectToAction(nameof(Notifications));
    }
}



