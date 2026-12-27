using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StockMind.Data;
using StockMind.Models;
using StockMind.Models.Database;
using StockMind.Services;
using Xunit;

namespace StockMind.PasswordRecovery.Tests;

public sealed class SellerVerificationTests
{
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj <</Type /Catalog>> endobj\ntrailer <</Root 1 0 R>>\n%%EOF\n");

    [Fact]
    public async Task RegistrationDocumentsPrivateAccessCorrectionsAndApprovalWorkEndToEnd()
    {
        await using var app = await PasswordRecoveryTestHost.StartAsync();
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StockMindDb>();
            // Verify additive startup preparation is safe to repeat on an existing database.
            await db.Database.ExecuteSqlRawAsync(StockMind.Migrations.AddSellerVerification.PrepareSql);
            await db.Database.ExecuteSqlRawAsync(StockMind.Migrations.AddSellerVerification.PrepareSql);
            var sellerRole = new Role { RoleName = "seller" };
            var adminRole = new Role { RoleName = "admin" };
            var admin = Member("verification-admin@example.invalid", adminRole);
            var other = Member("verification-other@example.invalid", sellerRole);
            other.SellerProfile = new SellerProfile { StoreName = "Other store", VerificationStatus = "pending" };
            db.Users.AddRange(admin, other);
            await db.SaveChangesAsync();
        }
        using var seller = app.CreateClient();
        var signup = await seller.GetStringAsync("/Account/Register?seller=true");
        Assert.True(signup.Contains("name=\"Verification.Registration\""), string.Join(" | ", Regex.Matches(signup, "name=\"[^\"]+\"").Select(m => m.Value)));
        Assert.Contains("name=\"Verification.Identity\"", signup);
        using var invalidRegistration = await Register(seller, Token(signup), includeDocuments: false);
        Assert.Equal(HttpStatusCode.OK, invalidRegistration.StatusCode);
        Assert.Contains("Upload your business registration", await invalidRegistration.Content.ReadAsStringAsync());
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StockMindDb>();
            Assert.False(await db.Users.AnyAsync(u => u.Email == "verification-owner@example.invalid"));
            Assert.Equal(0, await db.SellerVerificationRequests.CountAsync());
        }
        using var registered = await Register(seller, Token(signup));
        Assert.Equal(HttpStatusCode.Redirect, registered.StatusCode);
        Assert.Equal("/Account/SellerApplication", registered.Headers.Location?.OriginalString);
        Assert.Contains(registered.Headers.GetValues("Set-Cookie"), cookie => cookie.StartsWith("StockMind.SellerApplication="));
        Assert.DoesNotContain(registered.Headers.GetValues("Set-Cookie"), cookie => cookie.StartsWith("StockMind.Identity=") && !cookie.StartsWith("StockMind.Identity=;"));
        var page = await seller.GetStringAsync("/Account/SellerApplication");
        Assert.Contains("Your application is under review", page);
        Assert.DoesNotContain("id=\"profileMenu\"", page);
        foreach (var path in new[] { "/Seller/Listings", "/Seller/Index", "/Profile/Edit", "/Buyer/Index", "/Market", "/Home/Index", "/AdminVerification" })
        {
            using var lockedPage = await seller.GetAsync(path);
            Assert.Equal(HttpStatusCode.Redirect, lockedPage.StatusCode);
            Assert.EndsWith("/Account/SellerApplication", lockedPage.Headers.Location?.OriginalString);
        }
        await Login(seller, "verification-owner@example.invalid", "seller");
        using var stillLocked = await seller.GetAsync("/Seller/Listings");
        Assert.EndsWith("/Account/SellerApplication", stillLocked.Headers.Location?.OriginalString);
        long sellerId;
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StockMindDb>();
            var profile = await db.SellerProfiles.SingleAsync(s => s.User.Email == "verification-owner@example.invalid");
            sellerId = profile.SellerId;
            Assert.Equal("pending", profile.VerificationStatus);
        }
        using var locked = await seller.GetAsync("/Seller/Listings");
        Assert.EndsWith("/Account/SellerApplication", locked.Headers.Location?.OriginalString);

        using var adminClient = app.CreateClient();
        await Login(adminClient, "verification-admin@example.invalid", null);
        var adminPage = await adminClient.GetStringAsync("/AdminVerification");
        using var legacy = await adminClient.PostAsync("/Admin/Verify", Form(new()
        {
            ["id"] = sellerId.ToString(), ["approve"] = "true", ["__RequestVerificationToken"] = Token(adminPage)
        }));
        Assert.Contains("AdminVerification/Details", legacy.Headers.Location?.OriginalString);
        using var noCsrf = await seller.PostAsync("/Account/SubmitSellerApplication", new MultipartFormDataContent());
        Assert.Equal(HttpStatusCode.BadRequest, noCsrf.StatusCode);
        long firstId, documentId;
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StockMindDb>();
            var request = await db.SellerVerificationRequests.Include(r => r.Documents).SingleAsync();
            Assert.Equal("submitted", request.Status);
            Assert.Equal(2, request.Documents.Count);
            Assert.All(request.Documents, d => Assert.DoesNotContain("..", d.FileName));
            firstId = request.Id; documentId = request.Documents.First().Id;
            Assert.Equal("pending", await db.SellerProfiles.Where(s => s.SellerId == sellerId).Select(s => s.VerificationStatus).SingleAsync());
        }
        using var duplicate = await Submit(seller, Token(await seller.GetStringAsync("/Account/SellerApplication")));
        Assert.Equal(HttpStatusCode.Redirect, duplicate.StatusCode);
        using var download = await seller.GetAsync("/Account/ApplicationDocument/" + documentId);
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal(Pdf, await download.Content.ReadAsByteArrayAsync());
        Assert.Equal("attachment", download.Content.Headers.ContentDisposition?.DispositionType);
        Assert.True(download.Headers.CacheControl?.NoStore);
        using var otherSeller = app.CreateClient();
        await Login(otherSeller, "verification-other@example.invalid", "seller");
        using var stolen = await otherSeller.GetAsync("/Account/ApplicationDocument/" + documentId);
        Assert.Equal(HttpStatusCode.NotFound, stolen.StatusCode);
        using var buyer = app.CreateClient();
        await Login(buyer, PasswordRecoveryTestHost.Email, "buyer");
        using var buyerDownload = await buyer.GetAsync("/Account/ApplicationDocument/" + documentId);
        Assert.NotEqual(HttpStatusCode.OK, buyerDownload.StatusCode);
        using var buyerReview = await buyer.GetAsync("/AdminVerification");
        Assert.NotEqual(HttpStatusCode.OK, buyerReview.StatusCode);
        using var anonymous = app.CreateClient();
        using var anonymousDownload = await anonymous.GetAsync("/Account/ApplicationDocument/" + documentId);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousDownload.StatusCode);
        using var adminDownload = await adminClient.GetAsync("/AdminVerification/Document/" + documentId);
        Assert.Equal(HttpStatusCode.OK, adminDownload.StatusCode);

        var review = await adminClient.GetStringAsync("/AdminVerification/Details/" + firstId);
        using var missingChecks = await Review(adminClient, Token(review), firstId, "approved", false);
        Assert.Equal(HttpStatusCode.OK, missingChecks.StatusCode);
        Assert.Contains("Complete the required document checks", await missingChecks.Content.ReadAsStringAsync());
        using var missingReason = await Review(adminClient, Token(review), firstId, "changes_requested", false);
        Assert.Equal(HttpStatusCode.OK, missingReason.StatusCode);
        using var corrections = await Review(adminClient, Token(review), firstId, "changes_requested", false, "Please upload a clearer registration.");
        Assert.Equal(HttpStatusCode.Redirect, corrections.StatusCode);
        var correctedPage = await seller.GetStringAsync("/Account/SellerApplication");
        Assert.Contains("Please upload a clearer registration.", correctedPage);
        using var missingAuthority = await Submit(seller, Token(correctedPage), representative: true, includeConditional: false);
        Assert.Equal(HttpStatusCode.OK, missingAuthority.StatusCode);
        Assert.Contains("Upload your authorization letter", await missingAuthority.Content.ReadAsStringAsync());
        using var secondSubmit = await Submit(seller, Token(correctedPage), representative: true);
        Assert.Equal(HttpStatusCode.Redirect, secondSubmit.StatusCode);
        long secondId;
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StockMindDb>();
            Assert.Equal(2, await db.SellerVerificationRequests.CountAsync());
            secondId = await db.SellerVerificationRequests.MaxAsync(r => r.Id);
        }
        using var staleDecision = await Review(adminClient, Token(review), firstId, "approved", true);
        Assert.Equal(HttpStatusCode.Conflict, staleDecision.StatusCode);
        var secondReview = await adminClient.GetStringAsync("/AdminVerification/Details/" + secondId);
        using var approve = await Review(adminClient, Token(secondReview), secondId, "approved", true);
        Assert.Equal(HttpStatusCode.Redirect, approve.StatusCode);
        var approved = await seller.GetStringAsync("/Account/SellerApplication");
        Assert.Contains("Your application is approved", approved);
        Assert.DoesNotContain("id=\"verification-form\"", approved);
        using var beforeSignIn = await seller.GetAsync("/Seller/Index");
        Assert.EndsWith("/Account/SellerApplication", beforeSignIn.Headers.Location?.OriginalString);
        await Login(seller, "verification-owner@example.invalid", "seller");
        using var store = await seller.GetAsync("/Seller/Index");
        Assert.Equal("/Seller/StoreProfile", store.Headers.Location?.OriginalString);
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StockMindDb>();
            Assert.Equal("approved", await db.SellerProfiles.Where(s => s.SellerId == sellerId).Select(s => s.VerificationStatus).SingleAsync());
            Assert.Equal("changes_requested", (await db.SellerVerificationRequests.FindAsync(firstId))!.Status);
            var final = (await db.SellerVerificationRequests.FindAsync(secondId))!;
            Assert.Equal("approved", final.Status);
            Assert.NotNull(final.ReviewedByUserId);
            Assert.NotNull(final.ReviewedAt);
            Assert.True(await db.AuditLogs.AnyAsync(a => a.ActionName == "verification-approved"));
            var ownerId = await db.SellerProfiles.Where(s => s.SellerId == sellerId).Select(s => s.UserId).SingleAsync();
            Assert.True(await db.Notifications.AnyAsync(n => n.UserId == ownerId && n.Title.Contains("Approved")));
        }
    }

    [Fact]
    public async Task BuyerRegistrationNeedsNoBusinessDocumentsAndDoesNotEnterApprovalQueue()
    {
        await using var app = await PasswordRecoveryTestHost.StartAsync();
        using var buyer = app.CreateClient();
        var signup = await buyer.GetStringAsync("/Account/Register");
        Assert.Contains("id=\"sellerRegistrationDocuments\"", signup);
        using var created = await Register(buyer, Token(signup), includeDocuments: false, seller: false, email: "new-buyer@example.invalid");
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        Assert.DoesNotContain("SellerApplication", created.Headers.Location?.OriginalString ?? "");
        using var profile = await buyer.GetAsync("/Profile/Edit");
        Assert.Equal(HttpStatusCode.OK, profile.StatusCode);
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<StockMindDb>();
        Assert.Equal(0, await db.SellerVerificationRequests.CountAsync());
    }

    [Fact]
    public async Task ExistingSignedInSellerLosesSiteAccessWhenApprovalIsWithdrawn()
    {
        await using var app = await PasswordRecoveryTestHost.StartAsync();
        long sellerId;
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StockMindDb>();
            var user = Member("revoked-seller@example.invalid", new Role { RoleName = "seller" });
            user.SellerProfile = new SellerProfile { StoreName = "Store", VerificationStatus = "approved" };
            db.Users.Add(user); await db.SaveChangesAsync(); sellerId = user.SellerProfile.SellerId;
        }
        using var seller = app.CreateClient();
        await Login(seller, "revoked-seller@example.invalid", "seller");
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StockMindDb>();
            (await db.SellerProfiles.FindAsync(sellerId))!.VerificationStatus = "pending";
            await db.SaveChangesAsync();
        }
        using var denied = await seller.GetAsync("/Seller/Listings");
        Assert.Equal(HttpStatusCode.Redirect, denied.StatusCode);
        Assert.EndsWith("/Account/SellerApplication", denied.Headers.Location?.OriginalString);
        var application = await seller.GetStringAsync("/Account/SellerApplication");
        Assert.Contains("Complete your seller application", application);
        Assert.DoesNotContain("id=\"profileMenu\"", application);
    }

    [Fact]
    public async Task UploadsRejectExecutableDisguisedAsPdfAndOversizedFiles()
    {
        var executable = new FormFile(new MemoryStream("<script>bad()</script>"u8.ToArray()), 0, 22, "Identity", "id.pdf") { Headers = new HeaderDictionary(), ContentType = "application/pdf" };
        await Assert.ThrowsAsync<InvalidDataException>(() => SellerVerificationUploads.ReadAsync(executable, "identity", default));
        var oversized = new FormFile(Stream.Null, 0, SellerVerificationUploads.MaxFileBytes + 1, "Identity", "id.pdf");
        await Assert.ThrowsAsync<InvalidDataException>(() => SellerVerificationUploads.ReadAsync(oversized, "identity", default));
    }

    private static User Member(string email, Role role)
    {
        var user = new User { FullName = "Verification test", Email = email, Role = role, AccountStatus = "active", EmailVerified = true };
        user.PasswordHash = new PasswordHasher<User>().HashPassword(user, PasswordRecoveryTestHost.OldPassword);
        return user;
    }
    private static async Task Login(HttpClient client, string email, string? role)
    {
        var page = await client.GetStringAsync("/Account/Login");
        using var response = await client.PostAsync("/Account/Login", Form(new() { ["Email"] = email,
            ["Password"] = PasswordRecoveryTestHost.OldPassword, ["RequestedRole"] = role ?? "", ["__RequestVerificationToken"] = Token(page) }));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }
    private static async Task<HttpResponseMessage> Register(HttpClient client, string token, bool includeDocuments = true, bool seller = true, string email = "verification-owner@example.invalid")
    {
        using var body = new MultipartFormDataContent();
        foreach (var (key, value) in new Dictionary<string, string> { ["__RequestVerificationToken"] = token,
            ["FullName"] = "Business Owner", ["Email"] = email, ["Phone"] = "+962790000000", ["Country"] = "Jordan",
            ["City"] = "Amman", ["StreetAddress"] = "Example street 123", ["Password"] = PasswordRecoveryTestHost.OldPassword,
            ["ConfirmPassword"] = PasswordRecoveryTestHost.OldPassword, ["Seller"] = seller.ToString(), ["returnUrl"] = "/Seller/Listings",
            ["Verification.LegalBusinessName"] = "Verification business", ["Verification.RegistrationNumber"] = "TEST-001",
            ["Verification.BusinessAddress"] = "Amman example address", ["Verification.ApplicantCapacity"] = "owner", ["Verification.Declaration"] = "true" })
            body.Add(new StringContent(value), key);
        if (includeDocuments)
        {
            body.Add(new ByteArrayContent(Pdf), "Verification.Registration", "../../unsafe-registration.pdf");
            body.Add(new ByteArrayContent(Pdf), "Verification.Identity", "id.pdf");
        }
        return await client.PostAsync("/Account/Register", body);
    }
    private static async Task<HttpResponseMessage> Submit(HttpClient client, string token, bool includeDocuments = true, bool representative = false, bool includeConditional = true)
    {
        using var body = new MultipartFormDataContent();
        foreach (var (key, value) in new Dictionary<string, string> { ["__RequestVerificationToken"] = token,
            ["LegalBusinessName"] = "Verification business", ["RegistrationNumber"] = "TEST-001", ["BusinessAddress"] = "Amman example address",
            ["ApplicantCapacity"] = representative ? "representative" : "owner", ["RequiresActivityLicense"] = representative.ToString(), ["Declaration"] = "true" })
            body.Add(new StringContent(value), key);
        if (includeDocuments)
        {
            body.Add(new ByteArrayContent(Pdf), "Registration", "../../unsafe-registration.pdf");
            body.Add(new ByteArrayContent(Pdf), "Identity", "id.pdf");
            if (representative && includeConditional) { body.Add(new ByteArrayContent(Pdf), "Authorization", "authority.pdf"); body.Add(new ByteArrayContent(Pdf), "ActivityLicense", "license.pdf"); }
        }
        return await client.PostAsync("/Account/SubmitSellerApplication", body);
    }
    private static Task<HttpResponseMessage> Review(HttpClient client, string token, long id, string decision, bool checks, string notes = "")
        => client.PostAsync("/AdminVerification/Review", Form(new() { ["__RequestVerificationToken"] = token,
            ["Id"] = id.ToString(), ["Decision"] = decision, ["Notes"] = notes, ["RegistryChecked"] = checks.ToString(),
            ["IdentityChecked"] = checks.ToString(), ["AuthorityChecked"] = checks.ToString(), ["LicenseChecked"] = checks.ToString() }));
    private static string Token(string html) => WebUtility.HtmlDecode(Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);
    private static FormUrlEncodedContent Form(Dictionary<string, string> values) => new(values);
}
