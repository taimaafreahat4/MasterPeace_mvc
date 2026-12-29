using StockMind.Services;
using System.Net.Mail;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using StockMind.Data;
using StockMind.Models;
using StockMind.Models.Database;
using StockMind.Security;

namespace StockMind.Controllers;

public sealed class GoogleAccountController(StockMindDb db, IConfiguration config, IWebHostEnvironment environment) : Controller
{
    [HttpPost, EnableRateLimiting("account")]
    public async Task<IActionResult> Start(string? flow, string? returnUrl, string? role)
    {
        if (!GoogleAuthentication.IsConfigured(config) || !CanStartOnThisOrigin())
            return RedirectToAction("Login", "Account", new { notice = "google-unavailable" });

        var recovery = flow == "recovery";

        await HttpContext.SignOutAsync(GoogleAuthentication.ExternalCookie);
        var properties = new AuthenticationProperties { RedirectUri = Url.Action(nameof(Complete)) };
        properties.Items["recovery"] = recovery ? "true" : "false";
        properties.Items["returnUrl"] = Url.IsLocalUrl(returnUrl) ? returnUrl : null;
        return Challenge(properties, GoogleAuthentication.Scheme);
    }

    [HttpGet, EnableRateLimiting("account")]
    public async Task<IActionResult> Complete(CancellationToken cancellationToken)
    {
        var ticket = await ReadTicket();
        if (ticket is null) return GoogleFailed();
        var (member, linked, conflict) = await FindMember(ticket, cancellationToken);
        if (conflict) return await RejectTicket();
        if (member is null) return await RegistrationRequired(ticket);
        if (!CanContinue(ticket, member, linked)) return await RejectTicket();
        if (member is not null && !ticket.Recovery)
        {
            // A Google verified email may securely link an existing Stock Mind
            // account on its first Google sign-in, so returning members do not
            // have to complete the new-account form before entering the site.
            if (!linked)
            {
                db.GoogleAccountLinks.Add(new GoogleAccountLink { Subject = ticket.Subject, User = member });
                try
                {
                    await db.SaveChangesAsync(cancellationToken);
                }
                catch (DbUpdateException ex) when (ex.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 })
                {
                    return await RejectTicket();
                }
            }
            return await SignInMember(member, ticket);
        }
        return Show(new GoogleAccountForm
        {
            FullName = member is null ? ticket.Name : null,
            Role = member?.Role.RoleName ?? ticket.RequestedRole
        }, ticket, member);
    }

    [HttpPost, EnableRateLimiting("account")]
    public async Task<IActionResult> Complete(GoogleAccountForm form, CancellationToken cancellationToken)
    {
        var ticket = await ReadTicket();
        if (ticket is null) return GoogleFailed();
        var (member, linked, conflict) = await FindMember(ticket, cancellationToken);
        if (conflict) return await RejectTicket();
        if (member is null) return await RegistrationRequired(ticket);
        if (!CanContinue(ticket, member, linked)) return await RejectTicket();
        if (!linked)
        {
            db.GoogleAccountLinks.Add(new GoogleAccountLink { Subject = ticket.Subject, User = member });
            try { await db.SaveChangesAsync(cancellationToken); }
            catch (DbUpdateException ex) when (ex.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 })
            { return await RejectTicket(); }
        }
        if (ticket.Recovery)
        {
            await HttpContext.SignOutAsync(GoogleAuthentication.ExternalCookie);
            Response.Headers.CacheControl = "no-store";
            Response.Headers["Referrer-Policy"] = "no-referrer";
            var token = await AccountController.CreateResetTokenAsync(db, member, DateTime.UtcNow,
                TimeSpan.FromMinutes(10), cancellationToken);
            return RedirectToAction("ResetPassword", "Account", new { email = member.Email, token });
        }
        return await SignInMember(member, ticket);
    }

    private async Task<IActionResult> SignInMember(User member, GoogleTicket ticket)
    {
        await HttpContext.SignOutAsync(GoogleAuthentication.ExternalCookie);
        var seller = member.Role.RoleName == "seller";
        if (seller && !await db.SellerProfiles.AnyAsync(s => s.UserId == member.UserId && s.VerificationStatus == "approved"))
        {
            await PendingSellerAccess.BeginAsync(HttpContext, member);
            return RedirectToAction("SellerApplication", "Account");
        }
        await PendingSellerAccess.ClearAsync(HttpContext);
        await CartController.ImportGuestCartAsync(db, HttpContext.Session, member.UserId, seller);
        await AdminNotifications.QueueAsync(db,"User signed in with Google",member.FullName,"admin-activity:users");
        await db.SaveChangesAsync();
        await HttpContext.SignInAsync(DatabaseIdentity.CreateTicket(member));
        if (seller) return RedirectToAction("Index", "Seller");
        return Url.IsLocalUrl(ticket.ReturnUrl) ? LocalRedirect(ticket.ReturnUrl)
            : RedirectToAction("Index", seller ? "Seller" : "Market");
    }

    private async Task<(User? Member, bool Linked, bool Conflict)> FindMember(GoogleTicket ticket, CancellationToken cancellationToken)
    {
        var link = await db.GoogleAccountLinks.Include(link => link.User).ThenInclude(user => user.Role)
            .SingleOrDefaultAsync(link => link.Subject == ticket.Subject, cancellationToken);
        if (link is not null) return (link.User, true, !string.Equals(link.User.Email, ticket.Email, StringComparison.OrdinalIgnoreCase));

        var existing = await db.Users.Include(user => user.Role)
            .SingleOrDefaultAsync(user => user.Email == ticket.Email, cancellationToken);
        var conflict = existing is not null
            && await db.GoogleAccountLinks.AnyAsync(l => l.UserId == existing.UserId, cancellationToken);
        return (existing, false, conflict);
    }

    private static bool CanContinue(GoogleTicket ticket, User? member, bool linked) =>
        member is not null && (linked || ticket.AuthoritativeEmail) && member.AccountStatus == "active"
            && member.Role.RoleName is "buyer" or "seller";

    private ViewResult Show(GoogleAccountForm form, GoogleTicket ticket, User? member)
    {
        Response.Headers.CacheControl = "no-store";
        ViewBag.GoogleEmail = ticket.Email;
        ViewBag.NewAccount = member is null;
        ViewBag.Recovery = ticket.Recovery;
        ViewBag.SelectedRole = member?.Role.RoleName ?? ticket.RequestedRole;
        form.Role = ViewBag.SelectedRole as string;
        return View("~/Views/Account/GoogleComplete.cshtml", form);
    }

    private async Task<GoogleTicket?> ReadTicket()
    {
        if (!GoogleAuthentication.IsConfigured(config)) return null;
        if (await HttpContext.RequestServices.GetRequiredService<IAuthenticationSchemeProvider>()
            .GetSchemeAsync(GoogleAuthentication.ExternalCookie) is null) return null;
        var external = await HttpContext.AuthenticateAsync(GoogleAuthentication.ExternalCookie);
        if (!external.Succeeded || external.Principal is not { } principal
            || !bool.TryParse(principal.FindFirstValue(GoogleAuthentication.VerifiedEmail), out var verified) || !verified)
            return null;
        var email = principal.FindFirstValue(ClaimTypes.Email)?.Trim().ToLowerInvariant();
        var subject = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(subject) || subject.Length > 255 || subject.Any(c => !char.IsAscii(c))
            || email is null || email.Length > 255 || !MailAddress.TryCreate(email, out var address) || address.Address != email)
            return null;
        var hostedDomain = principal.FindFirstValue(GoogleAuthentication.HostedDomain);
        var authoritative = address.Host.Equals("gmail.com", StringComparison.OrdinalIgnoreCase)
            || !string.IsNullOrWhiteSpace(hostedDomain);
        var name = principal.FindFirstValue(ClaimTypes.Name)?.Trim();
        if (name?.Length > 90) name = name[..90];
        return new GoogleTicket(subject, email, name, authoritative,
            external.Properties?.GetString("recovery") == "true",
            external.Properties?.GetString("requestedRole"),
            external.Properties?.GetString("returnUrl"));
    }

    private bool CanStartOnThisOrigin() => Request.IsHttps || environment.IsDevelopment()
        && Uri.TryCreate($"http://{Request.Host}", UriKind.Absolute, out var origin) && origin.IsLoopback;

    private IActionResult GoogleFailed() => RedirectToAction("Login", "Account", new { notice = "google-failed" });

    private async Task<IActionResult> RegistrationRequired(GoogleTicket ticket)
    {
        await HttpContext.SignOutAsync(GoogleAuthentication.ExternalCookie);
        return RedirectToAction("Login", "Account", new { notice = "google-registration-required", returnUrl = ticket.ReturnUrl });
    }

    private async Task<IActionResult> RejectTicket()
    {
        await HttpContext.SignOutAsync(GoogleAuthentication.ExternalCookie);
        return GoogleFailed();
    }

    private sealed record GoogleTicket(string Subject, string Email, string? Name, bool AuthoritativeEmail,
        bool Recovery, string? RequestedRole, string? ReturnUrl);
}
