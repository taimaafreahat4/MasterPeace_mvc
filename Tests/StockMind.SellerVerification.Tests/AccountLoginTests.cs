using System.Net;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using StockMind.Data;
using StockMind.Models.Database;
using Xunit;

namespace StockMind.PasswordRecovery.Tests;

public sealed class AccountLoginTests
{
    [Theory]
    [InlineData("buyer", "/Market")]
    [InlineData("seller", "/Seller")]
    [InlineData("admin", "/Admin")]
    public async Task PasswordLoginUsesSavedRoleWithoutSelection(string role, string destination)
    {
        await using var app = await PasswordRecoveryTestHost.StartAsync();
        var email = "role-test@gmail.com";
        await Seed(app, email, role);
        var page = await app.Client.GetStringAsync("/Account/Login?role=buyer");
        Assert.DoesNotContain("buyerRole", page);
        Assert.DoesNotContain("sellerRole", page);
        Assert.DoesNotContain("Choose a role", page);
        using var response = await app.Client.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string,string> {
            ["Email"] = email, ["Password"] = PasswordRecoveryTestHost.OldPassword,
            ["__RequestVerificationToken"] = Token(page)
        }));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith(destination, response.Headers.Location?.OriginalString);
        Assert.Contains(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith("StockMind.Identity=") && !c.StartsWith("StockMind.Identity=;"));
    }

    [Theory]
    [InlineData("buyer", "active", true, true, "/Market")]
    [InlineData("seller", "active", true, true, "/Seller")]
    [InlineData("seller", "active", false, true, "/Account/SellerApplication")]
    [InlineData("buyer", "suspended", true, true, "google-failed")]
    [InlineData("buyer", "active", true, false, "google-registration-required")]
    public async Task GoogleChecksExistingEmailAndApproval(string role, string status, bool approved, bool registered, string destination)
    {
        await using var app = await PasswordRecoveryTestHost.StartAsync(enableGoogle: true);
        const string email = "google-login-test@gmail.com";
        if (registered) await Seed(app, email, role, status, approved);
        using var client = app.CreateClient();
        var login = await client.GetStringAsync("/Account/Login");
        var options = app.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get("StockMind.Google.Pending");
        var principal = new ClaimsPrincipal(new ClaimsIdentity(new[] {
            new Claim(ClaimTypes.NameIdentifier, "existing-google-subject"), new Claim(ClaimTypes.Email, email),
            new Claim("stockmind:google-email-verified", "true") }, "StockMind.Google.Pending"));
        var ticket = options.TicketDataFormat.Protect(new AuthenticationTicket(principal, new AuthenticationProperties(), "StockMind.Google.Pending"));
        client.DefaultRequestHeaders.Add("Cookie", options.Cookie.Name + "=" + ticket);
        using var response = await client.GetAsync("/GoogleAccount/Complete");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains(destination, response.Headers.Location?.OriginalString);
        if (!registered)
        {
            using var post = await client.PostAsync("/GoogleAccount/Complete", new FormUrlEncodedContent(new Dictionary<string,string> {
                ["__RequestVerificationToken"] = Token(login), ["Role"] = "seller", ["FullName"] = "Cannot create via Google"
            }));
            Assert.Contains("google-registration-required", post.Headers.Location?.OriginalString);
        }
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<StockMindDb>();
        Assert.Equal(registered ? 1 : 0, await db.Users.CountAsync(u => u.Email == email));
        Assert.Equal(registered && status == "active" ? 1 : 0, await db.GoogleAccountLinks.CountAsync());
        Assert.Equal(0, await db.SellerVerificationRequests.CountAsync());
    }

    private static async Task Seed(PasswordRecoveryTestHost app, string email, string role, string status = "active", bool approved = true)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<StockMindDb>();
        var savedRole = await db.Roles.SingleOrDefaultAsync(r => r.RoleName == role) ?? new Role { RoleName = role };
        var user = new User { FullName = "Login test", Email = email, Role = savedRole, AccountStatus = status, EmailVerified = true };
        user.PasswordHash = new PasswordHasher<User>().HashPassword(user, PasswordRecoveryTestHost.OldPassword);
        if (role == "seller") user.SellerProfile = new SellerProfile { StoreName = "Login store", VerificationStatus = approved ? "approved" : "pending" };
        db.Users.Add(user);
        await db.SaveChangesAsync();
    }

    private static string Token(string html) => WebUtility.HtmlDecode(Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);
}
