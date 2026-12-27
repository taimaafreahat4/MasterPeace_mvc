using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StockMind.Data;
using StockMind.Models;
using StockMind.Models.Database;
using Xunit;

namespace StockMind.PasswordRecovery.Tests;

public sealed class AiAvailabilityTests
{
    [Fact]
    public async Task PurchaseSavesWhileCommerceIsLockedAndConcurrentTrialsNeverExceedAllowance()
    {
        await using var host = await PasswordRecoveryTestHost.StartAsync();
        long sellerId, productId; int categoryId;
        await using (var seed = host.Services.CreateAsyncScope())
        {
            var db = seed.ServiceProvider.GetRequiredService<StockMindDb>();
            var user = new User { FullName = "AI availability test", Email = "ai-availability@example.invalid",
                Role = new Role { RoleName = "seller" }, AccountStatus = "active", EmailVerified = true };
            user.PasswordHash = new PasswordHasher<User>().HashPassword(user, PasswordRecoveryTestHost.OldPassword);
            var seller = new SellerProfile { User = user, StoreName = "AI test", BusinessCategory = "Clothing", Country = "Jordan", City = "Irbid", VerificationStatus = "approved" };
            var product = new Product { Seller = seller, Category = new Category { CategoryName = "Clothing", IsActive = true },
                ProductName = "Existing item", ProductCondition = "New", Status = "active", ApprovalStatus = "approved", Inventory = new Inventory { AvailableQuantity = 20 } };
            db.Products.Add(product); await db.SaveChangesAsync();
            sellerId = seller.SellerId; productId = product.ProductId; categoryId = product.CategoryId;
        }
        using var client = host.CreateClient();
        var login = await client.GetStringAsync("/Account/Login?role=seller");
        using var signedIn = await client.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string,string> {
            ["Email"]="ai-availability@example.invalid", ["Password"]=PasswordRecoveryTestHost.OldPassword, ["RequestedRole"]="seller", ["__RequestVerificationToken"]=Token(login) }));
        Assert.Equal(HttpStatusCode.Redirect, signedIn.StatusCode);
        var page = await client.GetStringAsync("/Purchase");
        var csrf = Token(page);
        using var surplus = await client.GetAsync("/Surplus");
        Assert.Equal(HttpStatusCode.OK, surplus.StatusCode);
        var forecast = await client.GetStringAsync("/DemandForecast?productId=" + productId);
        Assert.Contains("Demand forecast", forecast);
        using var forecastPdf = await client.PostAsync("/DemandForecast/Download", new FormUrlEncodedContent(new Dictionary<string,string> {
            ["__RequestVerificationToken"]=Token(forecast), ["productId"]=productId.ToString(), ["horizonDays"]="30", ["includeAi"]="false" }));
        Assert.Equal(HttpStatusCode.OK, forecastPdf.StatusCode);
        Assert.Equal("application/pdf", forecastPdf.Content.Headers.ContentType?.MediaType);

        await using var lockScope = host.Services.CreateAsyncScope();
        var blocker = lockScope.ServiceProvider.GetRequiredService<StockMindDb>();
        await using var commerce = await blocker.Database.BeginTransactionAsync();
        await blocker.Database.ExecuteSqlRawAsync("DECLARE @r int; EXEC @r=sys.sp_getapplock @Resource=N'StockMind.Commerce',@LockMode=N'Exclusive',@LockOwner=N'Transaction',@LockTimeout=1000; IF @r<0 THROW 50002,'Test could not hold commerce lock',1;");
        using var saved = await Submit("First new item");
        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        Assert.Contains("/Purchase/Report/", saved.Headers.Location?.OriginalString);
        var report = await client.GetStringAsync(saved.Headers.Location!);
        Assert.Contains("First new item", report);
        using var pdf = await client.GetAsync(saved.Headers.Location!.OriginalString.Replace("/Report/", "/Download/"));
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);
        var simultaneous = await Task.WhenAll(Submit("Concurrent item A"), Submit("Concurrent item B"));
        try
        {
            Assert.All(simultaneous, r => Assert.Equal(HttpStatusCode.Redirect, r.StatusCode));
            Assert.Single(simultaneous, r => r.Headers.Location!.OriginalString.Contains("/Purchase/Report/"));
            await using var checkScope = host.Services.CreateAsyncScope();
            var db = checkScope.ServiceProvider.GetRequiredService<StockMindDb>();
            Assert.Equal(2, await db.AdvisorAnalyses.CountAsync(a => a.SellerId == sellerId));
            Assert.Equal(2, (await db.Set<SellerFreePlan>().FindAsync(sellerId))!.AiTrialRunsUsed);
        }
        finally { foreach (var response in simultaneous) response.Dispose(); }

        Task<HttpResponseMessage> Submit(string name) => client.PostAsync("/Purchase", new FormUrlEncodedContent(new Dictionary<string,string> {
            ["__RequestVerificationToken"]=csrf,["ProductName"]=name,["CategoryId"]=categoryId.ToString(),["Quantity"]="10",
            ["UnitCost"]="3",["SellingPrice"]="6",["SupplierLeadTimeDays"]="7",["Planning.Channel"]="InStore",
            ["Planning.InboundTotal"]="0",["Planning.ReturnRatePercent"]="0",["Planning.BuyingBudget"]="1000",
            ["Planning.LocalComparablePrice"]="6",["ConfirmedCustomerUnits"]="10",["TargetSellingSeason"]="YearRound" }));
    }

    private static string Token(string html) => WebUtility.HtmlDecode(Regex.Match(html,"name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);
}
