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
    [InlineData("buyer", "/Market", null)]
    [InlineData("seller", "/Seller", null)]
    [InlineData("admin", "/Admin", null)]
    [InlineData("seller", "/Seller", "/Surplus")]
    [InlineData("seller", "/Seller", "/Home/Index")]
    [InlineData("buyer", "/Market/Favorites", "/Market/Favorites")]
    [InlineData("admin", "/Admin/Orders", "/Admin/Orders")]
    public async Task PasswordLoginUsesSavedRoleWithoutSelection(string role, string destination, string? returnUrl)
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
            ["returnUrl"] = returnUrl ?? "",
            ["__RequestVerificationToken"] = Token(page)
        }));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith(destination, response.Headers.Location?.OriginalString);
        Assert.Contains(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith("StockMind.Identity=") && !c.StartsWith("StockMind.Identity=;"));
        if (role == "seller")
        {
            using var dashboard = await app.Client.GetAsync(response.Headers.Location);
            Assert.Equal(HttpStatusCode.OK, dashboard.StatusCode);
            Assert.Contains("Store overview", await dashboard.Content.ReadAsStringAsync());
        }
    }

    [Theory]
    [InlineData("buyer", "active", true, true, "/Market", null, true)]
    [InlineData("seller", "active", true, true, "/Seller", null, true)]
    [InlineData("seller", "active", true, true, "/Seller", "/Surplus", true)]
    [InlineData("seller", "active", true, true, "/Seller", "/Home/Index", true)]
    [InlineData("buyer", "active", true, true, "/Market/Favorites", "/Market/Favorites", true)]
    [InlineData("seller", "active", false, true, "/Account/SellerApplication", "/Surplus", true)]
    [InlineData("buyer", "suspended", true, true, "google-failed", null, true)]
    [InlineData("buyer", "active", true, false, "google-registration-required", null, true)]
    [InlineData("buyer", "active", true, true, "google-failed", null, false)]
    public async Task GoogleChecksExistingEmailAndApproval(string role, string status, bool approved, bool registered, string destination, string? returnUrl, bool verified)
    {
        await using var app = await PasswordRecoveryTestHost.StartAsync(enableGoogle: true);
        const string email = "google-login-test@gmail.com";
        if (registered) await Seed(app, email, role, status, approved);
        using var client = app.CreateClient();
        var login = await client.GetStringAsync("/Account/Login");
        var options = app.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get("StockMind.Google.Pending");
        var principal = new ClaimsPrincipal(new ClaimsIdentity(new[] {
            new Claim(ClaimTypes.NameIdentifier, "existing-google-subject"), new Claim(ClaimTypes.Email, email),
            new Claim("stockmind:google-email-verified", verified ? "true" : "false") }, "StockMind.Google.Pending"));
        var properties = new AuthenticationProperties();
        if (returnUrl is not null) properties.Items["returnUrl"] = returnUrl;
        var ticket = options.TicketDataFormat.Protect(new AuthenticationTicket(principal, properties, "StockMind.Google.Pending"));
        client.DefaultRequestHeaders.Add("Cookie", options.Cookie.Name + "=" + ticket);
        using var response = await client.GetAsync("/GoogleAccount/Complete");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains(destination, response.Headers.Location?.OriginalString);
        if (registered && role == "seller" && approved && status == "active")
        {
            using var dashboard = await client.GetAsync(response.Headers.Location);
            Assert.Equal(HttpStatusCode.OK, dashboard.StatusCode);
            Assert.Contains("Store overview", await dashboard.Content.ReadAsStringAsync());
        }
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
        Assert.Equal(registered && status == "active" && verified ? 1 : 0, await db.GoogleAccountLinks.CountAsync());
        Assert.Equal(0, await db.SellerVerificationRequests.CountAsync());
    }

    [Fact]
    public async Task GoogleSignInAppearsOnlyOnLogin()
    {
        await using var app = await PasswordRecoveryTestHost.StartAsync(enableGoogle: true);
        var login = await app.Client.GetStringAsync("/Account/Login");
        var register = await app.Client.GetStringAsync("/Account/Register");
        var recovery = await app.Client.GetStringAsync("/Account/ForgotPassword");
        Assert.Contains("action=\"/GoogleAccount/Start\"", login);
        Assert.DoesNotContain("/GoogleAccount/Start", register);
        Assert.DoesNotContain("/GoogleAccount/Start", recovery);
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
