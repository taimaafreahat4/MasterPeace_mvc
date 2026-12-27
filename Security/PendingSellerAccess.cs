using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using StockMind.Data;
using StockMind.Models.Database;

namespace StockMind.Security;

// A receipt/status session, deliberately separate from the site's authentication cookie.
// It grants no role and cannot authorize any seller, buyer or administrator action.
internal static class PendingSellerAccess
{
    public const string Scheme = "StockMind.SellerApplication";
    private const string CurrentRequestId = "stockmind:pending-seller";

    public static async Task BeginAsync(HttpContext http, User member)
    {
        await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        var principal = new ClaimsPrincipal(new ClaimsIdentity(DatabaseIdentity.CreateTicket(member).Claims, Scheme));
        await http.SignInAsync(Scheme, principal, new AuthenticationProperties { IsPersistent = false });
        http.Items[CurrentRequestId] = member.UserId;
    }

    public static async Task<long?> UserIdAsync(HttpContext http)
    {
        if (http.Items[CurrentRequestId] is long current) return current;
        var result = await http.AuthenticateAsync(Scheme);
        return result.Succeeded && long.TryParse(result.Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
    }

    public static Task ClearAsync(HttpContext http) => http.SignOutAsync(Scheme);
}

internal sealed class SellerApplicationCookieEvents(StockMindDb db) : CookieAuthenticationEvents
{
    public override async Task ValidatePrincipal(CookieValidatePrincipalContext context)
    {
        if (long.TryParse(context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id))
        {
            var member = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.UserId == id
                && u.Role.RoleName == "seller" && u.AccountStatus == "active", context.HttpContext.RequestAborted);
            if (member is not null && DatabaseIdentity.PasswordIsCurrent(context.Principal!, member.PasswordHash)) return;
        }
        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(PendingSellerAccess.Scheme);
    }
}

internal sealed class PendingSellerGate : IAsyncActionFilter
{
    private static readonly HashSet<string> AccountActions = new(StringComparer.OrdinalIgnoreCase)
    {
        "Login", "Register", "Logout", "Denied", "ForgotPassword", "ResetPassword",
        "SellerApplication", "SubmitSellerApplication", "ApplicationStatus", "ApplicationDocument"
    };

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var controller = context.RouteData.Values["controller"]?.ToString();
        var action = context.RouteData.Values["action"]?.ToString() ?? "";
        if (controller == "GoogleAccount" || controller == "Account" && AccountActions.Contains(action)
            || context.HttpContext.User.Identity?.IsAuthenticated == true)
        {
            await next();
            return;
        }
        if (await PendingSellerAccess.UserIdAsync(context.HttpContext) is not null)
        {
            context.Result = new RedirectToActionResult("SellerApplication", "Account", null);
            return;
        }
        await next();
    }
}
