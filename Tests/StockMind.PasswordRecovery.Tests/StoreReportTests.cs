using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using StockMind.Data;
using StockMind.Models.Database;
using Xunit;

namespace StockMind.PasswordRecovery.Tests;

public sealed class StoreReportTests
{
    [Fact]
    public async Task FinancialReportAndRefreshUseTheSameAppliedPeriod()
    {
        await using var app = await PasswordRecoveryTestHost.StartAsync();
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<StockMindDb>();
        var admin = new User
        {
            FullName = "Report administrator", Email = "report-admin@example.invalid",
            Role = new Role { RoleName = "admin" }, AccountStatus = "active",
            EmailVerified = true, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow
        };
        admin.PasswordHash = new PasswordHasher<User>().HashPassword(admin, PasswordRecoveryTestHost.OldPassword);
        var seller = new User
        {
            FullName = "Report seller", Email = "report-seller@example.invalid",
            Role = new Role { RoleName = "seller" }, AccountStatus = "active",
            EmailVerified = true, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow
        };
        seller.PasswordHash = new PasswordHasher<User>().HashPassword(seller, PasswordRecoveryTestHost.OldPassword);
        var store = new SellerProfile { User = seller, StoreName = "Report test store", VerificationStatus = "approved" };
        db.AddRange(admin, store);
        await db.SaveChangesAsync();

        var date = new DateTime(2025, 1, 15, 12, 0, 0, DateTimeKind.Utc);
        db.MarketplaceCommissionEntries.Add(new MarketplaceCommissionEntry
        {
            SellerId = store.SellerId, StoreNameSnapshot = store.StoreName,
            IdempotencyKey = "report-test-sale", Quantity = 10, UnitPrice = 10m,
            GrossProductSales = 100m, NetProductSales = 100m, CommissionAmount = 30m,
            SellerEarnings = 70m, EligibilityAt = date, TransactionAt = date,
            SettlementMonth = new DateTime(2025, 1, 1), CreatedAt = date
        });
        db.MonthlyFinancialStatements.Add(new MonthlyFinancialStatement
        {
            SellerId = store.SellerId, StoreNameSnapshot = store.StoreName,
            StatementMonth = new DateTime(2025, 1, 1), NetProductSales = 100m,
            CommissionAmount = 30m, SellerEarnings = 70m, SettledAmount = 10m, OutstandingAmount = 20m
        });
        await db.SaveChangesAsync();

        using var client = app.CreateClient();
        var login = await client.GetStringAsync("/Account/Login?role=admin");
        var token = WebUtility.HtmlDecode(Regex.Match(login, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);
        Assert.NotEmpty(token);
        var response = await client.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = admin.Email, ["Password"] = PasswordRecoveryTestHost.OldPassword,
            ["RequestedRole"] = "admin", ["__RequestVerificationToken"] = token
        }));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        const string period = "?from=2025-01-01&to=2025-01-31";
        var page = await client.GetStringAsync("/StoreReports" + period);
        Assert.Contains("Financial summary", page);
        Assert.Contains("Report test store", page);
        Assert.Contains("JOD 100.00", page);
        Assert.Contains("JOD 20.00", page);
        Assert.Contains("data-from=\"2025-01-01\"", page);
        Assert.Contains("data-to=\"2025-01-31\"", page);
        Assert.Contains($"/StoreReports/Store/{store.SellerId}", page);
        Assert.DoesNotContain("id=\"report-chart\"", page);

        using var snapshot = JsonDocument.Parse(await client.GetStringAsync("/StoreReports/Snapshot" + period));
        var report = snapshot.RootElement.GetProperty("report");
        Assert.Equal(100m, report.GetProperty("netProductSales").GetDecimal());
        Assert.Equal(30m, report.GetProperty("commission").GetDecimal());
        var entry = Assert.Single(report.GetProperty("stores").EnumerateArray());
        Assert.Equal(70m, entry.GetProperty("sellerEarnings").GetDecimal());
        Assert.Equal(20m, entry.GetProperty("outstandingCommission").GetDecimal());
        var csv = await client.GetStringAsync("/StoreReports/Export" + period);
        Assert.Contains("100.00,30.00,70.00", csv);
    }
}
