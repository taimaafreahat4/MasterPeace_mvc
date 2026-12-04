using System.Net.Mail;
using StockMind.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.DataProtection;
using StockMind.Data;
using StockMind.Models;
using StockMind.Models.Database;
using StockMind.Services;
using System.Security.Cryptography;

namespace StockMind.Controllers;

public sealed class AccountController(StockMindDb db, IPasswordHasher<User> hasher,
    IPasswordResetEmailSender emailSender, IDataProtectionProvider protection, ILogger<AccountController> logger) : StockController
{
    private readonly ITimeLimitedDataProtector resetProtector = protection.CreateProtector("StockMind.Account.PasswordReset.v1").ToTimeLimitedDataProtector();

    public IActionResult Login(string? returnUrl, string? role)
    {
        ViewBag.ReturnUrl = returnUrl;
        var requestedRole = role?.Trim().ToLowerInvariant();
        return LoginView(new AccountForm { RequestedRole = requestedRole is "buyer" or "seller" ? requestedRole : null });
    }

    [HttpPost, EnableRateLimiting("account")]
    public async Task<IActionResult> Login(AccountForm form, string? returnUrl)
    {
        ViewBag.ReturnUrl = returnUrl;
        if (!ModelState.IsValid) return LoginView(form);
        var email = form.Email.Trim().ToLowerInvariant();
        var member = await db.Users.Include(u => u.Role).SingleOrDefaultAsync(u => u.Email == email);
        if (member is null || member.AccountStatus != "active"
            || !member.PasswordHash.StartsWith("AQAAAA", StringComparison.Ordinal)
            || hasher.VerifyHashedPassword(member, member.PasswordHash, form.Password) == PasswordVerificationResult.Failed)
        {
            ModelState.AddModelError("", "The email or password is invalid.");
            return LoginView(form);
        }

        var accountRole = member.Role.RoleName.Trim().ToLowerInvariant();
        var requestedRole = form.RequestedRole?.Trim().ToLowerInvariant();
        if (accountRole is not ("admin" or "buyer" or "seller"))
        {
            ModelState.AddModelError("", "This account does not have a supported sign-in role.");
            return LoginView(form);
        }

        // Buyer and seller accounts must choose their matching role. Admin accounts
        // are the only accounts allowed to sign in without a role selection.
        if (accountRole != "admin" && requestedRole != accountRole)
        {
            ModelState.AddModelError(nameof(form.RequestedRole), requestedRole is "buyer" or "seller"
                ? "This account cannot sign in with the selected role. Choose the role assigned to this account."
                : "Choose Buyer or Seller to sign in. Admin accounts can continue without a role selection.");
            return LoginView(form);
        }

        if (accountRole is "buyer" or "seller")
            await CartController.ImportGuestCartAsync(db, HttpContext.Session, member.UserId, accountRole == "seller");
        await SignIn(member);
        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction("Index",
            accountRole switch { "admin" => "Admin", "seller" => "Seller", _ => "Buyer" });
    }

    public IActionResult Register(bool seller = false, string? role = null, string? returnUrl = null)
    {
        ViewBag.ReturnUrl = returnUrl;
        return RegistrationView(new RegisterForm { Seller = seller || role == "seller" });
    }

    [HttpPost, EnableRateLimiting("account"), RequestSizeLimit(2_200_000)]
    public async Task<IActionResult> Register(RegisterForm form, string? returnUrl, CancellationToken cancellationToken)
    {
        ViewBag.ReturnUrl = returnUrl;
        if (!ModelState.IsValid) return RegistrationView(form);
        var email = form.Email.Trim().ToLowerInvariant();
        var username = await RegistrationUsername(email, form.Username, cancellationToken);
        if (await db.Users.AnyAsync(u => u.Email == email, cancellationToken)
            || await db.RegistrationProfiles.AnyAsync(p => p.Username == username, cancellationToken))
        {
            ModelState.AddModelError("", "The email or username is already registered.");
            return RegistrationView(form);
        }

        byte[]? photo = null;
        string? photoType = null;
        if (form.Photo is { Length: > 0 } upload)
        {
            if (upload.Length <= 2_097_152)
            {
                using var stream = new MemoryStream();
                await upload.CopyToAsync(stream, cancellationToken);
                photo = stream.ToArray();
                photoType = ImageType(photo);
            }
            if (photoType is null)
            {
                ModelState.AddModelError(nameof(form.Photo), "Choose a PNG or JPEG photo up to 2 MB.");
                return RegistrationView(form);
            }
        }

        var role = await db.Roles.SingleAsync(r => r.RoleName == (form.Seller ? "seller" : "buyer"), cancellationToken);
        var member = Create(hasher, role, email, form.FullName.Trim(), form.Password);
        member.Phone = form.Phone.Trim();
        member.Addresses.Add(new Address
        {
            RecipientName = member.FullName, Phone = member.Phone, Country = form.Country.Trim(),
            City = form.City.Trim(), StreetAddress = form.StreetAddress.Trim(), IsDefault = true
        });
        if (form.Seller) member.SellerProfile = new SellerProfile
        {
            StoreName = member.FullName, Country = form.Country.Trim(), City = form.City.Trim(), VerificationStatus = "pending"
        };
        db.RegistrationProfiles.Add(new RegistrationProfile
        {
            User = member, Username = username, Photo = photo, PhotoType = photoType
        });
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateException e) when (e.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 })
        {
            ModelState.AddModelError("", "The email or username is already registered.");
            return RegistrationView(form);
        }
        await CartController.ImportGuestCartAsync(db, HttpContext.Session, member.UserId, form.Seller);
        await SignIn(member);
        if (Url.IsLocalUrl(returnUrl)) return LocalRedirect(returnUrl);
        return RedirectToAction("Index", form.Seller ? "Seller" : "Buyer");
    }

    private ViewResult LoginView(AccountForm model) => View("~/Views/Preview/login/login.cshtml", model);

    private ViewResult RegistrationView(RegisterForm model) => View("~/Views/Preview/login/signup.cshtml", model);

    [HttpGet]
    public IActionResult ForgotPassword(string? email = null)
    {
        SetPasswordRecoveryHeaders(Response);
        return View("~/Views/Preview/login/forgot-password.cshtml", new ForgotPasswordForm { Email = email ?? "" });
    }

    [HttpPost, EnableRateLimiting("account")]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordForm form, CancellationToken cancellationToken)
    {
        SetPasswordRecoveryHeaders(Response);
        if (!ModelState.IsValid) return View("~/Views/Preview/login/forgot-password.cshtml", form);
        var email = form.Email.Trim().ToLowerInvariant();
        var member = await db.Users.SingleOrDefaultAsync(u => u.Email == email && u.AccountStatus == "active", cancellationToken);
        if (member is not null)
        {
            var payload = $"{member.UserId}\n{member.PasswordHash}";
            var token = resetProtector.Protect(payload, TimeSpan.FromMinutes(30));
            var link = Url.Action(nameof(ResetPassword), "Account", new { email, token }, Request.Scheme);
            try
            {
                await emailSender.SendAsync(member.Email, member.FullName, link!, cancellationToken);
                ViewBag.Sent = true;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Password reset email could not be delivered.");
                // Keep the response identical for registered and unregistered email addresses.
                ViewBag.Sent = true;
            }
        }
        else ViewBag.Sent = true;

        return View("~/Views/Preview/login/forgot-password.cshtml", new ForgotPasswordForm { Email = form.Email.Trim() });
    }

    [HttpGet]
    public async Task<IActionResult> ResetPassword(string? email, string? token, CancellationToken cancellationToken)
    {
        SetPasswordRecoveryHeaders(Response);
        var form = new ResetPasswordForm { Email = email?.Trim().ToLowerInvariant() ?? "", Token = token ?? "" };
        ViewBag.TokenValid = await FindResetUser(form.Email, form.Token, cancellationToken) is not null;
        return View("~/Views/Preview/login/reset-password.cshtml", form);
    }

    [HttpPost, EnableRateLimiting("account")]
    public async Task<IActionResult> ResetPassword(ResetPasswordForm form, CancellationToken cancellationToken)
    {
        SetPasswordRecoveryHeaders(Response);
        var member = await FindResetUser(form.Email.Trim().ToLowerInvariant(), form.Token, cancellationToken);
        if (member is null)
        {
            ViewBag.TokenValid = false;
            ModelState.AddModelError("", "This password reset link is invalid or has expired. Request a new one.");
            return View("~/Views/Preview/login/reset-password.cshtml", form);
        }
        if (!ModelState.IsValid)
        {
            ViewBag.TokenValid = true;
            return View("~/Views/Preview/login/reset-password.cshtml", form);
        }

        member.PasswordHash = hasher.HashPassword(member, form.Password);
        member.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return RedirectToAction(nameof(Login), new { notice = "password-reset" });
    }

    private static void SetPasswordRecoveryHeaders(HttpResponse response)
    {
        response.Headers.CacheControl = "no-store, no-cache";
        response.Headers.Pragma = "no-cache";
        response.Headers["Referrer-Policy"] = "no-referrer";
        response.Headers["X-Content-Type-Options"] = "nosniff";
    }

    private async Task<User?> FindResetUser(string email, string token, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(token)) return null;
        var member = await db.Users.SingleOrDefaultAsync(u => u.Email == email && u.AccountStatus == "active", cancellationToken);
        if (member is null) return null;
        try
        {
            var payload = resetProtector.Unprotect(token, out _);
            var separator = payload.IndexOf('\n');
            if (separator <= 0 || !long.TryParse(payload[..separator], out var userId) || userId != member.UserId) return null;
            var issuedAgainstHash = payload[(separator + 1)..];
            return CryptographicOperations.FixedTimeEquals(System.Text.Encoding.UTF8.GetBytes(issuedAgainstHash),
                System.Text.Encoding.UTF8.GetBytes(member.PasswordHash)) ? member : null;
        }
        catch (CryptographicException) { return null; }
        catch (ArgumentException) { return null; }
    }

    private async Task<string> RegistrationUsername(string email, string? requested, CancellationToken cancellationToken)
    {
        var source = string.IsNullOrWhiteSpace(requested) ? email.Split('@')[0] : requested.Trim();
        var baseName = new string(source.ToLowerInvariant().Where(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-').ToArray());
        baseName = baseName.Trim('.', '_', '-');
        if (baseName.Length < 3) baseName = "seller";
        baseName = baseName[..Math.Min(baseName.Length, 32)];

        var candidate = baseName;
        var suffix = 2;
        while (await db.RegistrationProfiles.AnyAsync(p => p.Username == candidate, cancellationToken))
        {
            var ending = suffix++.ToString(System.Globalization.CultureInfo.InvariantCulture);
            candidate = baseName[..Math.Min(baseName.Length, 40 - ending.Length)] + ending;
        }
        return candidate;
    }

    [Authorize]
    public async Task<IActionResult> Photo(CancellationToken cancellationToken)
    {
        var image = await db.RegistrationProfiles.Where(p => p.UserId == UserId)
            .Select(p => new { p.Photo, p.PhotoType }).SingleOrDefaultAsync(cancellationToken);
        if (image?.Photo is null || image.PhotoType is null) return NotFound();
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers.CacheControl = "private, no-store";
        return File(image.Photo, image.PhotoType);
    }

    internal static string? ImageType(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })) return "image/png";
        if (bytes.Length >= 8 && bytes.StartsWith(new byte[] { 255, 216, 255 })) return "image/jpeg";
        return null;
    }

    [Authorize, HttpPost]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync();
        return RedirectToAction("Index", "Home");
    }

    public IActionResult Denied() => StatusCode(403);

    private Task SignIn(User member) => HttpContext.SignInAsync(DatabaseIdentity.CreateTicket(member));

    internal static async Task ResetPassword(IServiceProvider services, string email)
    {
        var password = Environment.GetEnvironmentVariable("STOCKMIND_PROVISION_PASSWORD");
        if (password is null || password.Length is < 12 or > 128)
            throw new ArgumentException("Set STOCKMIND_PROVISION_PASSWORD (12–128 characters).");
        var canonicalEmail = email.Trim().ToLowerInvariant();
        var db = services.GetRequiredService<StockMindDb>();
        var member = await db.Users.SingleOrDefaultAsync(u => u.Email == canonicalEmail)
            ?? throw new InvalidOperationException("No account matches this email.");
        var hasher = services.GetRequiredService<IPasswordHasher<User>>();
        member.PasswordHash = hasher.HashPassword(member, password);
        member.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        Console.WriteLine("Password updated.");
    }

    private static User Create(IPasswordHasher<User> hasher, Role role, string email, string name, string password)
    {
        var member = new User { Role = role, Email = email, FullName = name, AccountStatus = "active" };
        member.PasswordHash = hasher.HashPassword(member, password);
        return member;
    }

    internal static async Task Provision(IServiceProvider services, string roleName, string email, string name)
    {
        var password = Environment.GetEnvironmentVariable("STOCKMIND_PROVISION_PASSWORD");
        email = email.Trim().ToLowerInvariant();
        if (password is null || password.Length is < 12 or > 128 || email.Length > 255
            || !MailAddress.TryCreate(email, out var address) || address.Address != email
            || string.IsNullOrWhiteSpace(name) || name.Length > 150 || roleName is not ("admin" or "buyer" or "seller"))
            throw new ArgumentException("Supply a valid role, email and name, and set STOCKMIND_PROVISION_PASSWORD (12–128 characters).");
        var db = services.GetRequiredService<StockMindDb>();
        var hasher = services.GetRequiredService<IPasswordHasher<User>>();
        var role = await db.Roles.SingleAsync(r => r.RoleName == roleName);
        if (await db.Users.AnyAsync(u => u.Email == email)) throw new InvalidOperationException("This email already exists.");
        var member = Create(hasher, role, email, name, password);
        if (roleName == "seller") member.SellerProfile = new SellerProfile { StoreName = name, VerificationStatus = "pending" };
        db.Users.Add(member);
        await db.SaveChangesAsync();
        Console.WriteLine("Account created.");
    }
}
