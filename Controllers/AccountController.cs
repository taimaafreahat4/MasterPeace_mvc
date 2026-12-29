using System.Net.Mail;
using System.Security.Claims;
using System.Text;
using StockMind.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using StockMind.Data;
using StockMind.Models;
using StockMind.Models.Database;
using StockMind.Services;
using System.Security.Cryptography;

namespace StockMind.Controllers;

public sealed partial class AccountController(StockMindDb db, IPasswordHasher<User> hasher,
    IPasswordResetEmailSender emailSender, IConfiguration configuration,
    ILogger<AccountController> logger, IWebHostEnvironment environment) : StockController
{
    internal const string PasswordResetPurpose = "StockMind.Account.PasswordReset.v1";

    public IActionResult Login(string? returnUrl, string? role)
    {
        ViewBag.ReturnUrl = returnUrl;
        return LoginView(new AccountForm
        {
            Email = TempData["PasswordResetEmail"] as string ?? ""
        });
    }

    [HttpPost, EnableRateLimiting("account")]
    public async Task<IActionResult> Login(AccountForm form, string? returnUrl, CancellationToken cancellationToken)
    {
        ViewBag.ReturnUrl = returnUrl;
        if (!ModelState.IsValid) return LoginView(form);
        var email = form.Email.Trim().ToLowerInvariant();
        var member = await db.Users.Include(u => u.Role).SingleOrDefaultAsync(u => u.Email == email);
        var passwordIsValid = member is not null && member.AccountStatus == "active"
            && await VerifyPasswordAndMigrateAsync(member, form.Password, cancellationToken);
        if (!passwordIsValid || member is null)
        {
            ModelState.AddModelError(nameof(form.Password), "The email or password is invalid.");
            return LoginView(form);
        }

        var accountRole = member.Role.RoleName.Trim().ToLowerInvariant();
        if (accountRole is not ("admin" or "buyer" or "seller"))
        {
            ModelState.AddModelError("", "This account does not have a supported sign-in role.");
            return LoginView(form);
        }

        if (accountRole == "seller" && !await db.SellerProfiles.AnyAsync(s => s.UserId == member.UserId && s.VerificationStatus == "approved", cancellationToken))
        {
            await PendingSellerAccess.BeginAsync(HttpContext, member);
            return RedirectToAction(nameof(SellerApplication));
        }
        await PendingSellerAccess.ClearAsync(HttpContext);
        if (accountRole is "buyer" or "seller")
        {
            await CartController.ImportGuestCartAsync(db, HttpContext.Session, member.UserId, accountRole == "seller");
            await ImportGuestCustomerAIHistoryAsync(member.UserId, cancellationToken);
            if (accountRole == "buyer")
                await MarketController.ImportGuestFavoritesAsync(db, HttpContext.Session, member.UserId, cancellationToken);
        }
        if (accountRole is "buyer" or "seller")
        {
            await StockMind.Services.AdminNotifications.QueueAsync(db,"User signed in",accountRole + ": " + member.FullName,"admin-activity:users",cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        }
        await SignIn(member);
        if (accountRole == "seller") return RedirectToAction("Index", "Seller");
        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction("Index",
            accountRole switch { "admin" => "Admin", "seller" => "Seller", _ => "Market" });
    }

    public IActionResult Register(bool seller = false, string? role = null, string? returnUrl = null)
    {
        ViewBag.ReturnUrl = returnUrl;
        return RegistrationView(new RegisterForm { Seller = seller || role == "seller" });
    }

    [HttpPost, EnableRateLimiting("account"), RequestSizeLimit(28_500_000)]
    [RequestFormLimits(MultipartBodyLengthLimit = 28_500_000)]
    public async Task<IActionResult> Register(RegisterForm form, string? returnUrl, CancellationToken cancellationToken)
    {
        ViewBag.ReturnUrl = returnUrl;
        List<SellerVerificationDocument> documents = [];
        if (form.Seller)
        {
            TryValidateModel(form.Verification, nameof(form.Verification));
            documents = await SellerVerificationUploads.ValidateAsync(form.Verification, ModelState, nameof(form.Verification), cancellationToken);
        }
        if (!ModelState.IsValid) return RegistrationView(form);
        var email = form.Email.Trim().ToLowerInvariant();
        var username = await RegistrationUsername(db, email, form.Username, cancellationToken);
        if (await db.Users.AnyAsync(u => u.Email == email, cancellationToken)
            || await db.RegistrationProfiles.AnyAsync(p => p.Username == username, cancellationToken))
        {
            ModelState.AddModelError(nameof(form.Email), "The email or username is already registered.");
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
        SellerVerificationRequest? verification = null;
        if (form.Seller)
        {
            verification = SellerVerificationUploads.Request(form.Verification, documents);
            verification.Seller = member.SellerProfile!;
            db.SellerVerificationRequests.Add(verification);
        }
        await using var registrationTransaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            await StockMind.Services.AdminNotifications.QueueAsync(db,
                form.Seller ? "New seller application" : "New buyer registration",
                $"{member.FullName} ({member.Email}) registered as {(form.Seller ? "seller" : "buyer")}.",
                form.Seller ? "seller-application" : "account-registration", cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            if (verification is not null)
            {
                db.AuditLogs.Add(new() { ActorUserId = member.UserId, EntityName = "SellerVerificationRequest",
                    EntityId = verification.Id.ToString(), ActionName = "verification-submitted", CreatedAt = DateTime.UtcNow });
                await db.SaveChangesAsync(cancellationToken);
            }
            await registrationTransaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException e) when (e.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 })
        {
            ModelState.AddModelError(nameof(form.Email), "The email or username is already registered.");
            return RegistrationView(form);
        }
        if (form.Seller)
        {
            await PendingSellerAccess.BeginAsync(HttpContext, member);
            return RedirectToAction(nameof(SellerApplication));
        }
        await PendingSellerAccess.ClearAsync(HttpContext);
        await CartController.ImportGuestCartAsync(db, HttpContext.Session, member.UserId, form.Seller);
        await ImportGuestCustomerAIHistoryAsync(member.UserId, cancellationToken);
        if (!form.Seller)
            await MarketController.ImportGuestFavoritesAsync(db, HttpContext.Session, member.UserId, cancellationToken);
        await SignIn(member);
        if (Url.IsLocalUrl(returnUrl)) return LocalRedirect(returnUrl);
        return RedirectToAction("Index", form.Seller ? "Seller" : "Market");
    }

    private ViewResult LoginView(AccountForm model) => View("~/Views/Preview/login/login.cshtml", model);

    private async Task ImportGuestCustomerAIHistoryAsync(long userId, CancellationToken cancellationToken)
    {
        var guestSessionId = HttpContext.Session.Id;
        var conversations = await db.CustomerAIConversations
            .Where(conversation => conversation.UserId == null && conversation.GuestSessionId == guestSessionId)
            .ToListAsync(cancellationToken);
        if (conversations.Count == 0) return;

        foreach (var conversation in conversations)
        {
            conversation.UserId = userId;
            conversation.GuestSessionId = null;
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    private ViewResult RegistrationView(RegisterForm model) => View("~/Views/Preview/login/signup.cshtml", model);

    [HttpGet]
    public IActionResult ForgotPassword(string? email = null)
    {
        SetPasswordRecoveryHeaders(Response);
        var address = User.Identity?.IsAuthenticated == true ? User.FindFirstValue(ClaimTypes.Email) : email;
        return View("~/Views/Preview/login/forgot-password.cshtml", new ForgotPasswordForm { Email = address ?? "" });
    }

    [HttpPost, EnableRateLimiting("account")]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordForm form, CancellationToken cancellationToken)
    {
        SetPasswordRecoveryHeaders(Response);
        var signedIn = User.Identity?.IsAuthenticated == true;
        var accounts = db.Users.AsNoTracking().Where(u => u.AccountStatus == "active");
        User? member = null;
        if (signedIn)
        {
            member = await accounts.SingleOrDefaultAsync(u => u.UserId == UserId, cancellationToken);
            if (member is null) return Challenge();
            form.Email = member.Email;
            ModelState.Remove(nameof(ForgotPasswordForm.Email));
        }
        if (!ModelState.IsValid) return View("~/Views/Preview/login/forgot-password.cshtml", form);
        // Check the provider before looking up an anonymous account. A service outage
        // must produce the same result for registered and unknown addresses.
        var origin = PasswordRecoveryOrigin();
        var issue = origin is null ? "Missing password recovery origin."
            : await emailSender.CheckConnectionAsync(cancellationToken);
        if (origin is null || issue is not null)
        {
            logger.LogWarning("Password recovery unavailable. {Reason}", issue);
            ViewBag.DeliveryUnavailable = true;
            return View("~/Views/Preview/login/forgot-password.cshtml", form);
        }

        if (!signedIn)
        {
            var email = form.Email.Trim().ToLowerInvariant();
            member = await accounts.SingleOrDefaultAsync(u => u.Email == email, cancellationToken);
        }
        if (member is not null)
        {
            var now = DateTime.UtcNow;
            var recentlySent = await db.PasswordResetTokens.AnyAsync(t => t.UserId == member.UserId &&
                t.UsedAt == null && t.CreatedAt > now.AddMinutes(-1), cancellationToken);
            if (!recentlySent)
            {
                var token = await CreateResetTokenAsync(db, member, now, TimeSpan.FromMinutes(30), cancellationToken);
                var path = Url.Action(nameof(ResetPassword), "Account", new { email = member.Email, token });
                string? resetUrl = null;
                try
                {
                    if (path is null) throw new InvalidOperationException("Missing reset route.");
                    resetUrl = new Uri(origin, path).AbsoluteUri;
                    await emailSender.SendAsync(member.Email, member.FullName, resetUrl, cancellationToken);
                }
                catch (Exception ex) when (ex is SmtpException or OperationCanceledException or InvalidOperationException or FormatException)
                {
                    var digest = HashResetToken(token);
                    await db.PasswordResetTokens.Where(t => t.TokenHash == digest && t.UsedAt == null)
                        .ExecuteUpdateAsync(update => update.SetProperty(t => t.UsedAt, DateTime.UtcNow), CancellationToken.None);
                    logger.LogWarning("Reset email could not be delivered. {Reason}",
                        ex is SmtpException smtp ? SmtpPasswordResetEmailSender.DeliveryError(smtp) : ex.GetType().Name);
                    if (signedIn)
                    {
                        ViewBag.DeliveryUnavailable = true;
                        return View("~/Views/Preview/login/forgot-password.cshtml", form);
                    }
                }
            }
        }

        ViewBag.RequestAccepted = true;
        return View("~/Views/Preview/login/forgot-password.cshtml", new ForgotPasswordForm { Email = form.Email.Trim() });
    }

    private Uri? PasswordRecoveryOrigin()
    {
        var configured = configuration["PasswordRecovery:PublicOrigin"];
        if (string.IsNullOrWhiteSpace(configured))
        {
            // Never derive a reset link from the request Host header. The fixed
            // loopback origins support the two local Visual Studio profiles only.
            if (!environment.IsDevelopment()) return null;
            return new Uri(Request.IsHttps ? "https://localhost:7186" : "http://localhost:5299");
        }

        var candidate = configured.Trim();
        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var origin)
            || origin.AbsolutePath != "/" || origin.Query.Length > 0 || origin.Fragment.Length > 0
            || origin.UserInfo.Length > 0)
            return null;
        return origin.Scheme == "https"
            || environment.IsDevelopment() && origin.IsLoopback && origin.Scheme == "http" ? origin : null;
    }

    [HttpGet, EnableRateLimiting("account")]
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
        var resetToken = await FindResetToken(form.Email?.Trim().ToLowerInvariant() ?? "", form.Token, cancellationToken);
        if (resetToken is null)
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

        var member = resetToken.User;
        var previousHash = member.PasswordHash;
        var newHash = hasher.HashPassword(member, form.Password);
        var updatedAt = DateTime.UtcNow;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var claimed = await db.PasswordResetTokens
            .Where(token => token.PasswordResetTokenId == resetToken.PasswordResetTokenId
                && token.UsedAt == null && token.ExpiresAt > updatedAt)
            .ExecuteUpdateAsync(update => update.SetProperty(token => token.UsedAt, updatedAt), cancellationToken);
        var changed = claimed == 1
            ? await db.Users.Where(u => u.UserId == member.UserId && u.Email == member.Email
                    && u.AccountStatus == "active" && u.PasswordHash == previousHash)
                .ExecuteUpdateAsync(update => update.SetProperty(u => u.PasswordHash, newHash)
                    .SetProperty(u => u.UpdatedAt, updatedAt), cancellationToken)
            : 0;
        if (claimed == 0 || changed == 0)
        {
            await transaction.RollbackAsync(cancellationToken);
            ViewBag.TokenValid = false;
            return View("~/Views/Preview/login/reset-password.cshtml", form);
        }
        await db.PasswordResetTokens.Where(t => t.UserId == member.UserId && t.UsedAt == null)
            .ExecuteUpdateAsync(update => update.SetProperty(t => t.UsedAt, updatedAt), cancellationToken);
        if (member.Role.RoleName is "buyer" or "seller")
        {
            await StockMind.Services.AdminNotifications.QueueAsync(db, "Account password changed",
                member.FullName, "admin-activity:users", cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);

        if (User.Identity?.IsAuthenticated == true && UserId == member.UserId)
            await HttpContext.SignOutAsync();
        try
        {
            await emailSender.SendPasswordChangedAsync(member.Email, member.FullName, cancellationToken);
        }
        catch (Exception ex) when (ex is SmtpException or InvalidOperationException or OperationCanceledException)
        {
            logger.LogWarning(ex, "Password changed notification could not be delivered.");
        }
        TempData["PasswordResetEmail"] = member.Email;
        return RedirectToAction(nameof(Login), new { notice = "password-reset", role = member.Role.RoleName });
    }

    private static void SetPasswordRecoveryHeaders(HttpResponse response)
    {
        response.Headers.CacheControl = "no-store, no-cache";
        response.Headers.Pragma = "no-cache";
        response.Headers["Referrer-Policy"] = "no-referrer";
        response.Headers["X-Content-Type-Options"] = "nosniff";
    }

    private async Task<User?> FindResetUser(string email, string token, CancellationToken cancellationToken) =>
        (await FindResetToken(email, token, cancellationToken))?.User;

    private async Task<PasswordResetToken?> FindResetToken(string email, string token, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(email) || email.Length > 255
            || string.IsNullOrWhiteSpace(token) || token.Length > 2048) return null;
        var tokenHash = HashResetToken(token);
        return await db.PasswordResetTokens.Include(reset => reset.User).ThenInclude(user => user.Role)
            .SingleOrDefaultAsync(reset => reset.TokenHash == tokenHash && reset.UsedAt == null
                && reset.ExpiresAt > DateTime.UtcNow && reset.User.Email == email
                && reset.User.AccountStatus == "active", cancellationToken);
    }

    internal static async Task<string> CreateResetTokenAsync(StockMindDb db, User member,
        DateTime now, TimeSpan lifetime, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,
            cancellationToken);
        await db.PasswordResetTokens.Where(token => token.UserId == member.UserId && token.UsedAt == null)
            .ExecuteUpdateAsync(update => update.SetProperty(token => token.UsedAt, now), cancellationToken);
        var raw = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        db.PasswordResetTokens.Add(new PasswordResetToken
        {
            UserId = member.UserId,
            TokenHash = HashResetToken(raw),
            CreatedAt = now,
            ExpiresAt = now.Add(lifetime)
        });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return raw;
    }

    private static string HashResetToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    private async Task<bool> VerifyPasswordAndMigrateAsync(User member, string password,
        CancellationToken cancellationToken)
    {
        if (member.PasswordHash.StartsWith("AQAAAA", StringComparison.Ordinal))
            return hasher.VerifyHashedPassword(member, member.PasswordHash, password) != PasswordVerificationResult.Failed;

        var expected = SHA256.HashData(Encoding.UTF8.GetBytes(member.PasswordHash));
        var supplied = SHA256.HashData(Encoding.UTF8.GetBytes(password));
        if (!CryptographicOperations.FixedTimeEquals(expected, supplied)) return false;
        var migrated = hasher.HashPassword(member, password);
        var updated = await db.Users.Where(user => user.UserId == member.UserId
                && user.PasswordHash == member.PasswordHash)
            .ExecuteUpdateAsync(update => update.SetProperty(user => user.PasswordHash, migrated)
                .SetProperty(user => user.UpdatedAt, DateTime.UtcNow), cancellationToken);
        if (updated == 1) member.PasswordHash = migrated;
        return true;
    }

    internal static async Task<string> RegistrationUsername(StockMindDb db, string email, string? requested, CancellationToken cancellationToken)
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

    [HttpPost]
    public async Task<IActionResult> Logout()
    {
        if (User.IsInRole("buyer") || User.IsInRole("seller"))
        {
            await StockMind.Services.AdminNotifications.QueueAsync(db,"User signed out",User.Identity?.Name ?? "Marketplace user","admin-activity:users");
            await db.SaveChangesAsync();
        }
        await HttpContext.SignOutAsync();
        await PendingSellerAccess.ClearAsync(HttpContext);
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

    internal static User Create(IPasswordHasher<User> hasher, Role role, string email, string name, string password)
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
