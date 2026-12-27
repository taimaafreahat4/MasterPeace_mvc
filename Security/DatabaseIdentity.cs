using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using StockMind.Data;
using StockMind.Models.Database;

namespace StockMind.Security;

internal sealed class DatabaseIdentity(StockMindDb db) : CookieAuthenticationEvents
{
    private const string PasswordRevision = "stockmind:password-revision";

    public static ClaimsPrincipal CreateTicket(User member) => new(new ClaimsIdentity(
    [
        new Claim(ClaimTypes.NameIdentifier, member.UserId.ToString()),
        new Claim(PasswordRevision, Fingerprint(member.PasswordHash))
    ], CookieAuthenticationDefaults.AuthenticationScheme));

    public override async Task ValidatePrincipal(CookieValidatePrincipalContext context)
    {
        var ticket = context.Principal;
        if (long.TryParse(ticket?.FindFirstValue(ClaimTypes.NameIdentifier), out var id))
        {
            var current = await db.Users.AsNoTracking().Where(u => u.UserId == id && u.AccountStatus == "active")
                .Select(u => new { u.PasswordHash, u.Role.RoleName, u.FullName, u.Email,
                    SellerStatus = u.SellerProfile == null ? null : u.SellerProfile.VerificationStatus })
                .SingleOrDefaultAsync(context.HttpContext.RequestAborted);

            if (current is not null && current.RoleName is "buyer" or "seller" or "admin"
                && PasswordIsCurrent(ticket!, current.PasswordHash))
            {
                if (current.RoleName == "seller" && current.SellerStatus != "approved")
                {
                    context.RejectPrincipal();
                    await PendingSellerAccess.BeginAsync(context.HttpContext, new User { UserId = id, PasswordHash = current.PasswordHash });
                    return;
                }
                // The role is available to authorization for this request and is never written to the cookie.
                var claims = ticket.Claims.Where(c => c.Type != ClaimTypes.Role && c.Type != ClaimTypes.Name && c.Type != ClaimTypes.Email)
                    .Append(new Claim(ClaimTypes.Role, current.RoleName))
                    .Append(new Claim(ClaimTypes.Name, current.FullName))
                    .Append(new Claim(ClaimTypes.Email, current.Email));
                context.ReplacePrincipal(new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme)));
                return;
            }
        }

        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync();
    }

    internal static bool PasswordIsCurrent(ClaimsPrincipal ticket, string passwordHash)
        => ticket.FindFirstValue(PasswordRevision) == Fingerprint(passwordHash);

    public override async Task RedirectToLogin(RedirectContext<CookieAuthenticationOptions> context)
    {
        if (await PendingSellerAccess.UserIdAsync(context.HttpContext) is not null)
            context.Response.Redirect(context.Request.PathBase.Add("/Account/SellerApplication"));
        else await base.RedirectToLogin(context);
    }

    private static string Fingerprint(string passwordHash) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(passwordHash)));
}
