using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StockMind.Data;
using StockMind.Models.Database;
using Xunit;

namespace StockMind.PasswordRecovery.Tests;

public sealed class WholeLotPricingTests
{
    [Theory]
    [InlineData(100, 900)]
    [InlineData(999, 8991)]
    public async Task SellerUnitPriceIsMultipliedOnceForWholeLotAndCart(int units, decimal total)
    {
        await using var app = await PasswordRecoveryTestHost.StartAsync();
        long productId;
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StockMindDb>();
            var seller = new User { FullName = "Lot seller", Email = "lot-seller@example.invalid", Role = new Role { RoleName = "seller" }, AccountStatus = "active", EmailVerified = true };
            seller.PasswordHash = new PasswordHasher<User>().HashPassword(seller, PasswordRecoveryTestHost.OldPassword);
            var product = new Product { Seller = new SellerProfile { User = seller, StoreName = "Lot store", BusinessCategory = "Clothing", VerificationStatus = "approved" },
                Category = new Category { CategoryName = "Clothing", IsActive = true }, ProductName = "Lot product", ProductCondition = "New", Status = "active", ApprovalStatus = "approved",
                Inventory = new Inventory { AvailableQuantity = units },
                ProductImages = [new ProductImage { ImageUrl = "https://example.invalid/photo.jpg", IsPrimary = true }],
                Listings = [new Listing { SellingMethod = "whole_lot", LotPrice = total, LotUnits = units, ListingQuantity = units, MinOrderQuantity = 1, Status = "active" }] };
            db.Products.Add(product);
            await db.SaveChangesAsync();
            productId = product.ProductId;
        }
        using var sellerClient = app.CreateClient();
        var loginPage = await sellerClient.GetStringAsync("/Account/Login?role=seller");
        using var login = await sellerClient.PostAsync("/Account/Login", Form(new() { ["Email"] = "lot-seller@example.invalid", ["Password"] = PasswordRecoveryTestHost.OldPassword, ["RequestedRole"] = "seller", ["__RequestVerificationToken"] = Token(loginPage) }));
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        var edit = await sellerClient.GetStringAsync("/Seller/Listings?edit=" + productId);
        Assert.Matches("name=\"Price\"[^>]*value=\"9(?:\\.0+)?\"", edit);
        using var save = await sellerClient.PostAsync("/Seller/Edit", Form(new() { ["Id"] = productId.ToString(), ["Name"] = "Lot product", ["WholeLot"] = "true", ["Price"] = "9", ["Quantity"] = units.ToString(), ["Minimum"] = "1", ["Condition"] = "New", ["__RequestVerificationToken"] = Token(edit) }));
        Assert.Equal(HttpStatusCode.Redirect, save.StatusCode);
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StockMindDb>();
            var listing = await db.Listings.Include(l => l.Product).SingleAsync(l => l.ProductId == productId);
            Assert.Equal(total, listing.LotPrice);
            Assert.Equal(units, listing.LotUnits);
            listing.Status = "active"; listing.Product.Status = "active"; listing.Product.ApprovalStatus = "approved";
            var buyer = await db.Users.SingleAsync(u => u.Email == PasswordRecoveryTestHost.Email);
            db.Carts.Add(new Cart { UserId = buyer.UserId, CartItems = [new CartItem { ListingId = listing.ListingId, Quantity = 1 }] });
            await db.SaveChangesAsync();
        }
        using var buyerClient = app.CreateClient();
        using var buyerLogin = await buyerClient.PostAsync("/Account/Login", Form(new() { ["Email"] = PasswordRecoveryTestHost.Email, ["Password"] = PasswordRecoveryTestHost.OldPassword, ["RequestedRole"] = "buyer", ["__RequestVerificationToken"] = Token(await buyerClient.GetStringAsync("/Account/Login")) }));
        Assert.Equal(HttpStatusCode.Redirect, buyerLogin.StatusCode);
        var cart = await buyerClient.GetStringAsync("/Cart/Index");
        Assert.Contains("JOD " + total.ToString("N2", System.Globalization.CultureInfo.InvariantCulture), cart);
        Assert.Contains($"<strong>{units} <span>units</span></strong>", cart);
        Assert.Contains("JOD 9.00", cart);
        var checkout = await buyerClient.GetStringAsync("/Cart/Checkout");
        Assert.Contains($"<span>Quantity</span> × {units}", checkout);
        Assert.Contains("JOD " + total.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), checkout);
    }

    private static string Token(string html) => WebUtility.HtmlDecode(Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);
    private static FormUrlEncodedContent Form(Dictionary<string, string> values) => new(values);
}
