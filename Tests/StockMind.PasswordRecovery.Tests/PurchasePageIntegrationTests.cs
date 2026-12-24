using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StockMind.Data;
using StockMind.Models;
using StockMind.Models.Database;
using StockMind.Services;
using Xunit;

namespace StockMind.PasswordRecovery.Tests;

public sealed class PurchasePageIntegrationTests
{
    [Fact]
    public async Task AuthorizedSellerGetsMatchingPreviewSavedReportAndPdfWithOllamaOffline()
    {
        var browserScript = Environment.GetEnvironmentVariable("STOCKMIND_PURCHASE_BROWSER_SCRIPT");
        await using var host = await PasswordRecoveryTestHost.StartAsync(useKestrel: browserScript is not null);
        var category = await SeedSeller(host);
        using var client = host.CreateClient();
        using var login = await client.PostAsync("/Account/Login", Form(
            ("Email", "purchase-qa@example.invalid"), ("Password", PasswordRecoveryTestHost.OldPassword), ("RequestedRole", "seller"),
            ("__RequestVerificationToken", await Token(client, "/Account/Login?role=seller"))));
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        var csrf = await Token(client, "/Purchase");
        var goldenDeadline = new DateTime(2027, 3, 4);
        var demoDeadline = goldenDeadline >= DateTime.UtcNow.Date.AddDays(8) ? goldenDeadline : DateTime.UtcNow.Date.AddDays(72);
        var fields = new[] {
            ("__RequestVerificationToken", csrf), ("ProductName", "accesories"), ("CategoryId", category.ToString(CultureInfo.InvariantCulture)),
            ("Planning.Channel", "InStore"), ("Quantity", "444"), ("UnitCost", "4.00"), ("SellingPrice", "6.00"), ("SupplierLeadTimeDays", "8"),
            ("Planning.InboundTotal", "20"), ("Planning.CustomsTotal", "10"), ("Planning.TaxesTotal", "5"), ("Planning.PackagingTotal", "4.64"),
            ("Planning.ReturnRatePercent", "5"), ("Planning.QuantityDiscountPercent", "3"),
            ("ConfirmedCustomerUnits", "3"), ("ComparableProduct", "Similar item"),
            ("ComparableUnitsSold30Days", "10"), ("VisitorsPerDay", "56"), ("TargetSellingSeason", "Spring"),
            ("NeededBy", demoDeadline.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
        };
        using var preview = await client.PostAsync("/Purchase/PreviewQuote", Form(fields));
        preview.EnsureSuccessStatusCode();
        using var values = await preview.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("JOD 768.44", values!.RootElement.GetProperty("profit").GetString());
        Assert.Equal("JOD 1,762.36", values.RootElement.GetProperty("investment").GetString());
        Assert.Equal("310", values.RootElement.GetProperty("breakeven").GetString());
        Assert.Equal("28.8%", values.RootElement.GetProperty("margin").GetString());
        using var submit = await client.PostAsync("/Purchase", Form(fields));
        Assert.True(submit.StatusCode == HttpStatusCode.Redirect,
            $"Quote did not save: HTTP {(int)submit.StatusCode} " + await submit.Content.ReadAsStringAsync());
        var reportUrl = submit.Headers.Location!.ToString();
        var report = WebUtility.HtmlDecode(await client.GetStringAsync(reportUrl));
        Assert.Contains("Trial order", report);
        Assert.Contains("JOD 768.44", report);
        Assert.Contains("JOD 1,762.36", report);
        Assert.Contains("Not used to decide whether this new product is worth buying", report);
        Assert.DoesNotContain("914", report);
        Assert.DoesNotContain("Explanation written with AI", report);
        var download = reportUrl.Replace("/Report/", "/Download/", StringComparison.Ordinal);
        using var pdf = await client.GetAsync(download);
        pdf.EnsureSuccessStatusCode();
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);
        if (browserScript is not null)
        {
            var baselineUrl = await SeedLegacyReport(host, category);
            await RunBrowser(browserScript, client.BaseAddress!, reportUrl, baselineUrl);
        }
    }

    private static async Task<int> SeedSeller(PasswordRecoveryTestHost host)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<StockMindDb>();
        var now = DateTime.UtcNow;
        var category = new Category { CategoryName = "Clothing", IsActive = true };
        var user = new User
        {
            Role = new Role { RoleName = "seller" }, FullName = "Purchase QA", Email = "purchase-qa@example.invalid",
            AccountStatus = "active", EmailVerified = true, CreatedAt = now, UpdatedAt = now
        };
        user.PasswordHash = new PasswordHasher<User>().HashPassword(user, PasswordRecoveryTestHost.OldPassword);
        var seller = new SellerProfile { User = user, StoreName = "QA Store", BusinessCategory = "Clothing",
            City = "Irbid", Country = "Jordan", VerificationStatus = "approved", CreatedAt = now };
        db.Products.Add(new Product { Seller = seller, Category = category, ProductName = "Existing clothing",
            Status = "active", ApprovalStatus = "approved", ProductCondition = "New", CreatedAt = now.AddDays(-100), UpdatedAt = now,
            Inventory = new Inventory { AvailableQuantity = 914, LastUpdated = now } });
        await db.SaveChangesAsync();
        return category.CategoryId;
    }

    private static async Task<string> SeedLegacyReport(PasswordRecoveryTestHost host, int category)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<StockMindDb>();
        var seller = await db.SellerProfiles.SingleAsync(x => x.StoreName == "QA Store");
        var quote = PurchaseQuoteTests.Golden();
        var evidence = new PurchaseEvidenceSnapshot(null, "Irbid",
            new(0, null, null, null, 0, null, null));
        var today = new DateOnly(2026, 12, 23);
        var current = PurchaseDecisionEngine.Evaluate(quote, today, "Irbid", null, null, null, evidence);
        var legacy = FirstPurchaseAssessment.Evaluate(quote, today, "Irbid", null);
        var checks = current.Details!.Reasons;
        var costs = new PurchaseEconomics(3.97m, 20, 20m / 444, 1762.36m, 0, 0, .30m, 0, 5.70m, 1.73m, 28.83m, null);
        legacy = legacy with
        {
            Details = current.Details with
            { Snapshot = null, DemandSource = "Comparable sales entered by you" },
            Fit = legacy.Fit! with { Factors = checks }
        };
        var row = new AdvisorAnalysis { SellerId = seller.SellerId, CategoryId = category, ProductName = quote.ProductName,
            PurchaseQuantity = quote.Quantity, PurchaseUnitCost = quote.UnitCost, ExpectedSellingPrice = quote.SellingPrice,
            CreatedAt = new DateTime(2026, 12, 23), Recommendation = "Adjust delivery timing",
            AnalysisJson = JsonSerializer.Serialize(new PurchaseScenario(null, null, null, null, 0)
            { FirstPurchase = legacy, CategoryStockOnHand = 914, CategoryUnitsSoldLast90Days = 0, SupplierLeadTimeDays = 8 }) };
        db.AdvisorAnalyses.Add(row);
        await db.SaveChangesAsync();
        return $"/Purchase/Report/{row.AnalysisId}";
    }

    private static async Task<string> Token(HttpClient client, string url)
    {
        var source = await client.GetStringAsync(url);
        var match = Regex.Match(source, """name="__RequestVerificationToken"[^>]*value="([^"]+)""");
        Assert.True(match.Success, $"No verification token found at {url}.");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    private static FormUrlEncodedContent Form(params (string Key, string Value)[] values)
        => new(values.Select(value => KeyValuePair.Create(value.Key, value.Value)));

    private static async Task RunBrowser(string script, Uri address, string reportUrl, string baselineUrl)
    {
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("STOCKMIND_QA_NODE") ?? "node")
            { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var arg in new[] { script, address.ToString(), reportUrl, baselineUrl }) start.ArgumentList.Add(arg);
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        try { await process.WaitForExitAsync(timeout.Token); }
        finally { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        Assert.True(process.ExitCode == 0, await stdout + await stderr);
    }
}
