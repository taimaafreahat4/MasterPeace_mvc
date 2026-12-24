using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StockMind.Data;
using StockMind.Models.Database;
using Xunit;

namespace StockMind.PasswordRecovery.Tests;

public sealed class PasswordRecoveryIntegrationTests
{
    [Fact]
    public async Task ExistingAndUnknownEmailsShowTheSameGenericNotice()
    {
        await using var app = await PasswordRecoveryTestHost.StartAsync();

        var existing = await SubmitForgotAsync(app.Client, PasswordRecoveryTestHost.Email);
        var unknown = await SubmitForgotAsync(app.Client, "not-registered@example.invalid");

        Assert.Equal(HttpStatusCode.OK, existing.Status);
        Assert.Equal(HttpStatusCode.OK, unknown.Status);
        Assert.Equal(Notice(existing.Body), Notice(unknown.Body));
        Assert.Contains("If the address matches an active account", existing.Body);
        Assert.Single(app.EmailSender.Emails);
        Assert.Equal(2, app.EmailSender.ConnectionChecks);
        Assert.DoesNotContain(app.EmailSender.Emails[0].ResetUrl, existing.Body, StringComparison.Ordinal);
        Assert.DoesNotContain(app.EmailSender.Emails[0].ResetUrl, unknown.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvalidEmailIsRejectedBeforeDelivery()
    {
        await using var app = await PasswordRecoveryTestHost.StartAsync();
        var token = await GetAntiForgeryTokenAsync(app.Client, "/Account/ForgotPassword");
        using var response = await app.Client.PostAsync("/Account/ForgotPassword", Form(
            ("Email", "not-an-email"), ("__RequestVerificationToken", token)));
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("valid", body, StringComparison.OrdinalIgnoreCase);
        Assert.Matches("""(?is)<input\b(?=[^>]*\bname="Email")(?=[^>]*\bdata-server-validation="[^"]+")[^>]*>""", body);
        Assert.Empty(app.EmailSender.Emails);
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<StockMindDb>();
        Assert.Empty(await db.PasswordResetTokens.ToListAsync());
    }

    [Fact]
    public async Task TokenIsRandomHashedExpiresInThirtyMinutesAndNewRequestInvalidatesOldToken()
    {
        await using var app = await PasswordRecoveryTestHost.StartAsync();
        var first = await RequestResetLinkAsync(app);
        var (email, firstToken) = ParseLink(first.ResetUrl);
        PasswordResetToken saved;
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StockMindDb>();
            saved = await db.PasswordResetTokens.SingleAsync();
            var expectedHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(firstToken))).ToLowerInvariant();
            Assert.Equal(expectedHash, saved.TokenHash);
            Assert.NotEqual(firstToken, saved.TokenHash);
            Assert.Equal(PasswordRecoveryTestHost.Email, email);
            Assert.InRange(saved.ExpiresAt - saved.CreatedAt, TimeSpan.FromMinutes(29), TimeSpan.FromMinutes(31));
            saved.CreatedAt = DateTime.UtcNow.AddMinutes(-2);
            await db.SaveChangesAsync();
        }

        var second = await RequestResetLinkAsync(app);
        var (_, secondToken) = ParseLink(second.ResetUrl);
        Assert.NotEqual(firstToken, secondToken);
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StockMindDb>();
            var tokens = await db.PasswordResetTokens.OrderBy(token => token.PasswordResetTokenId).ToListAsync();
            Assert.Equal(2, tokens.Count);
            Assert.NotNull(tokens[0].UsedAt);
            Assert.Null(tokens[1].UsedAt);
            Assert.Equal(1, tokens.Count(token => token.UsedAt is null));
        }

        var oldLink = new Uri(first.ResetUrl);
        using var oldPage = await app.Client.GetAsync(oldLink.PathAndQuery);
        Assert.Contains("This reset link is invalid or expired", await oldPage.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ValidTokenChangesHashedPasswordOnceAndInvalidatesExistingLoginCookies()
    {
        await using var app = await PasswordRecoveryTestHost.StartAsync();
        using var oldSession = app.CreateClient();
        await SignInBuyerAsync(oldSession);
        using (var before = await oldSession.GetAsync("/Account/ForgotPassword"))
            Assert.Contains("Change your password", await before.Content.ReadAsStringAsync());

        var email = await RequestResetLinkAsync(app);
        var (address, rawToken) = ParseLink(email.ResetUrl);
        var link = new Uri(email.ResetUrl);
        using var resetPage = await app.Client.GetAsync(link.PathAndQuery);
        var resetHtml = await resetPage.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, resetPage.StatusCode);
        Assert.Contains("Create a new password", resetHtml);
        var csrf = AntiForgeryToken(resetHtml);

        using var reset = await app.Client.PostAsync("/Account/ResetPassword", Form(
            ("Email", address), ("Token", rawToken), ("Password", PasswordRecoveryTestHost.NewPassword),
            ("ConfirmPassword", PasswordRecoveryTestHost.NewPassword), ("__RequestVerificationToken", csrf)));
        Assert.Equal(HttpStatusCode.Redirect, reset.StatusCode);

        string updatedHash;
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StockMindDb>();
            var user = await db.Users.SingleAsync(candidate => candidate.Email == PasswordRecoveryTestHost.Email);
            updatedHash = user.PasswordHash;
            Assert.NotEqual(PasswordRecoveryTestHost.NewPassword, updatedHash);
            Assert.NotEqual(PasswordRecoveryTestHost.OldPassword, updatedHash);
            Assert.NotEqual(PasswordVerificationResult.Failed,
                new PasswordHasher<User>().VerifyHashedPassword(user, updatedHash, PasswordRecoveryTestHost.NewPassword));
            Assert.NotNull((await db.PasswordResetTokens.SingleAsync()).UsedAt);
        }

        using (var oldCookieRequest = await oldSession.GetAsync("/Account/ForgotPassword"))
            Assert.Contains("Forgot your password?", await oldCookieRequest.Content.ReadAsStringAsync());

        var csrfAgain = await GetAntiForgeryTokenAsync(app.Client, "/Account/ForgotPassword");
        using var replay = await app.Client.PostAsync("/Account/ResetPassword", Form(
            ("Email", address), ("Token", rawToken), ("Password", "Another-password-789"),
            ("ConfirmPassword", "Another-password-789"), ("__RequestVerificationToken", csrfAgain)));
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Contains("This reset link is invalid or expired", await replay.Content.ReadAsStringAsync());
        await using var verifyScope = app.Services.CreateAsyncScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<StockMindDb>();
        Assert.Equal(updatedHash, (await verifyDb.Users.SingleAsync(user => user.Email == address)).PasswordHash);

        Assert.DoesNotContain(app.Logs.Entries,
            entry => entry.Contains(rawToken, StringComparison.Ordinal)
                || entry.Contains(PasswordRecoveryTestHost.NewPassword, StringComparison.Ordinal)
                || entry.Contains(email.ResetUrl, StringComparison.Ordinal));
    }

    [Fact]
    public async Task MissingWrongAndExpiredTokensCannotChangePassword()
    {
        await using var app = await PasswordRecoveryTestHost.StartAsync();
        string startingHash;
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StockMindDb>();
            startingHash = (await db.Users.SingleAsync(user => user.Email == PasswordRecoveryTestHost.Email)).PasswordHash;
        }

        using (var noCsrf = await app.Client.PostAsync("/Account/ForgotPassword", Form(("Email", PasswordRecoveryTestHost.Email))))
            Assert.Equal(HttpStatusCode.BadRequest, noCsrf.StatusCode);

        var csrf = await GetAntiForgeryTokenAsync(app.Client, "/Account/ForgotPassword");
        using var missing = await app.Client.PostAsync("/Account/ResetPassword", Form(
            ("Email", PasswordRecoveryTestHost.Email), ("Token", ""), ("Password", PasswordRecoveryTestHost.NewPassword),
            ("ConfirmPassword", PasswordRecoveryTestHost.NewPassword), ("__RequestVerificationToken", csrf)));
        Assert.Equal(HttpStatusCode.OK, missing.StatusCode);
        Assert.Contains("This reset link is invalid or expired", await missing.Content.ReadAsStringAsync());

        var email = await RequestResetLinkAsync(app);
        var (address, validToken) = ParseLink(email.ResetUrl);
        var wrongToken = (validToken[0] == '0' ? "1" : "0") + validToken[1..];
        csrf = await GetAntiForgeryTokenAsync(app.Client, "/Account/ForgotPassword");
        using var wrong = await app.Client.PostAsync("/Account/ResetPassword", Form(
            ("Email", address), ("Token", wrongToken), ("Password", PasswordRecoveryTestHost.NewPassword),
            ("ConfirmPassword", PasswordRecoveryTestHost.NewPassword), ("__RequestVerificationToken", csrf)));
        Assert.Equal(HttpStatusCode.OK, wrong.StatusCode);
        Assert.Contains("This reset link is invalid or expired", await wrong.Content.ReadAsStringAsync());

        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StockMindDb>();
            var saved = await db.PasswordResetTokens.SingleAsync();
            saved.ExpiresAt = DateTime.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();
        }
        var link = new Uri(email.ResetUrl);
        using var expiredPage = await app.Client.GetAsync(link.PathAndQuery);
        Assert.Contains("This reset link is invalid or expired", await expiredPage.Content.ReadAsStringAsync());
        csrf = await GetAntiForgeryTokenAsync(app.Client, "/Account/ForgotPassword");
        using var expired = await app.Client.PostAsync("/Account/ResetPassword", Form(
            ("Email", address), ("Token", validToken), ("Password", PasswordRecoveryTestHost.NewPassword),
            ("ConfirmPassword", PasswordRecoveryTestHost.NewPassword), ("__RequestVerificationToken", csrf)));
        Assert.Equal(HttpStatusCode.OK, expired.StatusCode);
        Assert.Contains("This reset link is invalid or expired", await expired.Content.ReadAsStringAsync());

        await using var verifyScope = app.Services.CreateAsyncScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<StockMindDb>();
        Assert.Equal(startingHash, (await verifyDb.Users.SingleAsync(user => user.Email == address)).PasswordHash);
        Assert.Null((await verifyDb.PasswordResetTokens.SingleAsync()).UsedAt);
    }

    [Fact]
    public async Task PasswordPolicyAndConfirmationAreEnforcedOnServer()
    {
        await using var app = await PasswordRecoveryTestHost.StartAsync();
        var email = await RequestResetLinkAsync(app);
        var (address, rawToken) = ParseLink(email.ResetUrl);
        var link = new Uri(email.ResetUrl);
        using var page = await app.Client.GetAsync(link.PathAndQuery);
        var csrf = AntiForgeryToken(await page.Content.ReadAsStringAsync());

        using var invalid = await app.Client.PostAsync("/Account/ResetPassword", Form(
            ("Email", address), ("Token", rawToken), ("Password", "short"),
            ("ConfirmPassword", "different"), ("__RequestVerificationToken", csrf)));
        Assert.Equal(HttpStatusCode.OK, invalid.StatusCode);
        Assert.Contains("Create a new password", await invalid.Content.ReadAsStringAsync());

        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<StockMindDb>();
        var token = await db.PasswordResetTokens.SingleAsync();
        var user = await db.Users.SingleAsync(candidate => candidate.Email == address);
        Assert.Null(token.UsedAt);
        Assert.NotEqual("short", user.PasswordHash);
    }

    private static async Task<ResetEmail> RequestResetLinkAsync(PasswordRecoveryTestHost app)
    {
        var previousCount = app.EmailSender.Emails.Count;
        var result = await SubmitForgotAsync(app.Client, PasswordRecoveryTestHost.Email);
        Assert.Equal(HttpStatusCode.OK, result.Status);
        var messages = app.EmailSender.Emails;
        Assert.Equal(previousCount + 1, messages.Count);
        return messages[^1];
    }

    private static async Task<(HttpStatusCode Status, string Body)> SubmitForgotAsync(HttpClient client, string email)
    {
        var csrf = await GetAntiForgeryTokenAsync(client, "/Account/ForgotPassword");
        using var response = await client.PostAsync("/Account/ForgotPassword", Form(
            ("Email", email), ("__RequestVerificationToken", csrf)));
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private static async Task<string> GetAntiForgeryTokenAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return AntiForgeryToken(await response.Content.ReadAsStringAsync());
    }

    private static string AntiForgeryToken(string html)
    {
        var input = Regex.Match(html, "<input[^>]*name=\"__RequestVerificationToken\"[^>]*>", RegexOptions.IgnoreCase);
        Assert.True(input.Success, "Expected the MVC page to include an anti-forgery token.");
        var value = Regex.Match(input.Value, "value=\"([^\"]+)\"", RegexOptions.IgnoreCase);
        Assert.True(value.Success, "Expected the anti-forgery field to include a value.");
        return WebUtility.HtmlDecode(value.Groups[1].Value);
    }

    private static FormUrlEncodedContent Form(params (string Name, string Value)[] values) =>
        new(values.Select(value => new KeyValuePair<string, string>(value.Name, value.Value)));

    private static (string Email, string Token) ParseLink(string url)
    {
        var uri = new Uri(url);
        var query = QueryHelpers.ParseQuery(uri.Query);
        return (query["email"].ToString(), query["token"].ToString());
    }

    private static string Notice(string html)
    {
        var notice = Regex.Match(html, "<div class=\"recovery-message\"[^>]*>(.*?)</div>", RegexOptions.Singleline);
        Assert.True(notice.Success, "Expected a generic recovery notice.");
        return WebUtility.HtmlDecode(Regex.Replace(notice.Groups[1].Value, "<[^>]+>", "")).Trim();
    }

    private static async Task SignInBuyerAsync(HttpClient client)
    {
        var csrf = await GetAntiForgeryTokenAsync(client, "/Account/Login?role=buyer");
        using var response = await client.PostAsync("/Account/Login", Form(
            ("Email", PasswordRecoveryTestHost.Email), ("Password", PasswordRecoveryTestHost.OldPassword),
            ("RequestedRole", "buyer"), ("__RequestVerificationToken", csrf)));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }
}
