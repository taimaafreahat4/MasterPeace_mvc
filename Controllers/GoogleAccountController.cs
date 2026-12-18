using System.Net.Mail;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using StockMind.Data;
using StockMind.Models;
using StockMind.Models.Database;
using StockMind.Security;

namespace StockMind.Controllers;

public sealed class GoogleAccountController(StockMindDb db, IConfiguration config, IWebHostEnvironment environment,
    IPasswordHasher<User> hasher) : Controller
{
    [HttpPost, EnableRateLimiting("account")]
    public async Task<IActionResult> Start(string? flow, string? returnUrl, string? role)
    {
        if (!GoogleAuthentication.IsConfigured(config) || !CanStartOnThisOrigin())
            return RedirectToAction("Login", "Account", new { notice = "google-unavailable" });

        var recovery = flow == "recovery";
        var requestedRole = role?.Trim().ToLowerInvariant();
        if (!recovery && requestedRole is not ("buyer" or "seller"))
            return RedirectToAction("Login", "Account", new { notice = "google-role-required" });

        await HttpContext.SignOutAsync(GoogleAuthentication.ExternalCookie);
        var properties = new AuthenticationProperties { RedirectUri = Url.Action(nameof(Complete)) };
        properties.Items["recovery"] = recovery ? "true" : "false";
        properties.Items["requestedRole"] = recovery ? null : requestedRole;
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
        if (!ticket.Recovery && member is not null && member.Role.RoleName != ticket.RequestedRole)
            return await RejectRoleMismatch();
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
        if (!ticket.Recovery && member is not null && member.Role.RoleName != ticket.RequestedRole)
            return await RejectRoleMismatch();
        if (!CanContinue(ticket, member, linked)) return await RejectTicket();

        if (!ticket.Recovery && form.Role != ticket.RequestedRole)
            return await RejectTicket();
        if (member is null)
        {
            Require(form.FullName, nameof(form.FullName), "Enter your full name.");
            Require(form.Phone, nameof(form.Phone), "Enter your phone number.");
            Require(form.Country, nameof(form.Country), "Enter your country.");
            Require(form.City, nameof(form.City), "Enter your city.");
            Require(form.StreetAddress, nameof(form.StreetAddress), "Enter your street address.");
        }
        if (!ModelState.IsValid) return Show(form, ticket, member);

        if (member is null)
        {
            var role = await db.Roles.SingleAsync(r => r.RoleName == ticket.RequestedRole, cancellationToken);
            member = AccountController.Create(hasher, role, ticket.Email, form.FullName!.Trim(),
                Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
            member.EmailVerified = true;
            member.Phone = form.Phone!.Trim();
            member.Addresses.Add(new Address
            {
                RecipientName = member.FullName, Phone = member.Phone, Country = form.Country!.Trim(),
                City = form.City!.Trim(), StreetAddress = form.StreetAddress!.Trim(), IsDefault = true
            });
            if (form.Role == "seller")
                member.SellerProfile = new SellerProfile
                {
                    StoreName = member.FullName, Country = form.Country.Trim(),
                    City = form.City.Trim(), VerificationStatus = "pending"
                };
            var username = await AccountController.RegistrationUsername(db, ticket.Email, null, cancellationToken);
            db.RegistrationProfiles.Add(new RegistrationProfile { User = member, Username = username });
        }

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
        await CartController.ImportGuestCartAsync(db, HttpContext.Session, member.UserId, seller);
        await HttpContext.SignInAsync(DatabaseIdentity.CreateTicket(member));
        return Url.IsLocalUrl(ticket.ReturnUrl) ? LocalRedirect(ticket.ReturnUrl)
            : RedirectToAction("Index", seller ? "Seller" : "Market");
    }

    private async Task<(User? Member, bool Linked, bool Conflict)> FindMember(GoogleTicket ticket, CancellationToken cancellationToken)
    {
        var link = await db.GoogleAccountLinks.Include(link => link.User).ThenInclude(user => user.Role)
            .SingleOrDefaultAsync(link => link.Subject == ticket.Subject, cancellationToken);
        if (link is not null) return (link.User, true, false);

        var existing = await db.Users.Include(user => user.Role)
            .SingleOrDefaultAsync(user => user.Email == ticket.Email, cancellationToken);
        var conflict = existing is not null
            && await db.GoogleAccountLinks.AnyAsync(l => l.UserId == existing.UserId, cancellationToken);
        return (existing, false, conflict);
    }

    private static bool CanContinue(GoogleTicket ticket, User? member, bool linked) =>
        member is null ? !ticket.Recovery && ticket.AuthoritativeEmail
            && ticket.RequestedRole is "buyer" or "seller"
        : (linked || ticket.AuthoritativeEmail) && member.AccountStatus == "active"
            && member.Role.RoleName is "buyer" or "seller"
            && (ticket.Recovery || member.Role.RoleName == ticket.RequestedRole);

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

    private void Require(string? value, string field, string message)
    {
        if (string.IsNullOrWhiteSpace(value)) ModelState.AddModelError(field, message);
    }

    private IActionResult GoogleFailed() => RedirectToAction("Login", "Account", new { notice = "google-failed" });

    private async Task<IActionResult> RejectRoleMismatch()
    {
        await HttpContext.SignOutAsync(GoogleAuthentication.ExternalCookie);
        return RedirectToAction("Login", "Account", new { notice = "google-role-mismatch" });
    }

    private async Task<IActionResult> RejectTicket()
    {
        await HttpContext.SignOutAsync(GoogleAuthentication.ExternalCookie);
        return GoogleFailed();
    }

    private sealed record GoogleTicket(string Subject, string Email, string? Name, bool AuthoritativeEmail,
        bool Recovery, string? RequestedRole, string? ReturnUrl);
}
