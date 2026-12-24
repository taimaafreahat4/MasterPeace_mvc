using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StockMind.Data;
using StockMind.Models;
using StockMind.Models.Database;
using StockMind.Services;
using Xunit;

namespace StockMind.PasswordRecovery.Tests;

public sealed class CustomerAssistantTests
{
    [Fact]
    public async Task SavingBundlePublishesOnePurchasableOfferInBundleSection()
    {
        await using var app = await PasswordRecoveryTestHost.StartAsync();
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<StockMindDb>();
        var seller = NewUser("seller", "bundle-publish@example.invalid");
        var store = new SellerProfile { User = seller, StoreName = "Bundle shop", VerificationStatus = "approved", BusinessCategory = "Clothing" };
        var category = new Category { CategoryName = "Clothing", IsActive = true };
        var socks = Offer(store, category, "Cotton socks", "approved", 35);
        var shoes = Offer(store, category, "Running shoes", "approved", 18);
        var location = new SellerLocation { Seller = store, Name = "Shop", IsActive = true };
        socks.Product.LocationInventories.Add(new ProductLocationInventory { Location = location, AvailableQuantity = 35 });
        shoes.Product.LocationInventories.Add(new ProductLocationInventory { Location = location, AvailableQuantity = 18 });
        var pair = new SellerProductComplement { Seller = store, Product = socks.Product, ComplementProduct = shoes.Product, IsActive = true, ConfirmedReason = "Running kit" };
        db.AddRange(socks, shoes, pair);
        await db.SaveChangesAsync();
        var socksUrl = $"/Market/ProductPhoto/{socks.Product.ProductId}";
        var shoesUrl = $"/Market/ProductPhoto/{shoes.Product.ProductId}";
        socks.Product.ProductImages.Add(new ProductImage { ImageUrl = socksUrl, IsPrimary = true });
        shoes.Product.ProductImages.Add(new ProductImage { ImageUrl = shoesUrl, IsPrimary = true });
        await db.SaveChangesAsync();
        var controller = ActivatorUtilities.CreateInstance<StockMind.Controllers.SurplusController>(scope.ServiceProvider);
        controller.ControllerContext = new Microsoft.AspNetCore.Mvc.ControllerContext { HttpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext
        {
            User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(new[] {
                new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, seller.UserId.ToString()),
                new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.Role, "seller") }, "test"))
        }};
        var result = await controller.ConfirmBundle(new BundleReviewForm { ComplementId = pair.ComplementId, LocationId = location.LocationId, Quantity = 3, BundlePrice = 25.5m }, default);
        Assert.IsType<Microsoft.AspNetCore.Mvc.RedirectToActionResult>(result);
        var bundle = await db.Products.Include(p => p.Listings).Include(p => p.Inventory).SingleAsync(p => p.Sku != null && p.Sku.StartsWith("SM-BUNDLE-"));
        Assert.Equal("approved", bundle.ApprovalStatus);
        Assert.Equal("active", Assert.Single(bundle.Listings).Status);
        Assert.Equal(25.5m, bundle.Listings.Single().UnitPrice);
        Assert.Equal(3, bundle.Inventory!.AvailableQuantity);
        Assert.Equal(3, socks.Product.Inventory!.ReservedQuantity);
        Assert.Equal(3, shoes.Product.Inventory!.ReservedQuantity);
        var page = WebUtility.HtmlDecode(await app.Client.GetStringAsync("/Market/Index?offer=bundle"));
        Assert.Contains("Cotton socks + Running shoes", page);
        Assert.Contains($"src=\"{socksUrl}\"", page);
        Assert.Contains($"src=\"{shoesUrl}\"", page);
        Assert.Contains("data-market-card-cart", page);
        var detail = await app.Client.GetStringAsync($"/Market/Details/{bundle.Listings.Single().ListingId}");
        Assert.Contains($"src=\"{socksUrl}\"", detail);
        Assert.Contains($"src=\"{shoesUrl}\"", detail);
        using var owner = app.CreateClient();
        var login = await owner.GetStringAsync("/Account/Login?role=seller");
        var token = WebUtility.HtmlDecode(Regex.Match(login, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);
        var signedIn = await owner.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = seller.Email, ["Password"] = PasswordRecoveryTestHost.OldPassword,
            ["RequestedRole"] = "seller", ["__RequestVerificationToken"] = token
        }));
        Assert.Equal(HttpStatusCode.Redirect, signedIn.StatusCode);
        var ownerPage = await owner.GetStringAsync("/Market/Index?offer=bundle&minPrice=&maxPrice=&minStock=&rating=&city=&sort=recommended");
        Assert.Contains("Manage bundle", ownerPage);
        Assert.Contains($"src=\"{socksUrl}\"", ownerPage);
        Assert.Contains($"src=\"{shoesUrl}\"", ownerPage);
        Assert.DoesNotContain("data-market-card-cart", ownerPage);
        Assert.Contains("Bundles", page);
        await controller.SubmitBundle((await db.SellerBundleDrafts.SingleAsync()).BundleDraftId, default);
        Assert.Equal(1, await db.Products.CountAsync(p => p.Sku != null && p.Sku.StartsWith("SM-BUNDLE-")));
    }

    [Fact]
    public async Task BundleReservationAuditAllowsZeroWithoutAllowingZeroSales()
    {
        await using var app = await PasswordRecoveryTestHost.StartAsync();
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<StockMindDb>();
        var seller = NewUser("seller", "bundle-audit@example.invalid");
        var store = new SellerProfile { User = seller, StoreName = "Bundle store", VerificationStatus = "approved", BusinessCategory = "Clothing" };
        var offer = Offer(store, new Category { CategoryName = "Clothing", IsActive = true }, "Socks", "approved", 35);
        db.Add(offer);
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE dbo.InventoryMovements ADD CONSTRAINT CK__Inventory__Quant__339FAB6E CHECK (QuantityChange <> 0)");
        await db.Database.ExecuteSqlRawAsync(StockMind.Migrations.AllowBundleReservationAudit.PrepareSql);
        // Preparation is also safe when a database already has the corrected constraint.
        await db.Database.ExecuteSqlRawAsync(StockMind.Migrations.AllowBundleReservationAudit.PrepareSql);
        foreach (var type in new[] { "bundle_reservation", "bundle_release" })
            db.InventoryMovements.Add(new InventoryMovement { Inventory = offer.Product.Inventory!, MovementType = type, QuantityChange = 0, Reason = "Bundle reservation audit" });
        await db.SaveChangesAsync();
        Assert.Equal(2, await db.InventoryMovements.CountAsync());
        Assert.Equal(35, offer.Product.Inventory!.AvailableQuantity);
        db.InventoryMovements.Add(new InventoryMovement { Inventory = offer.Product.Inventory, MovementType = "sale", QuantityChange = 0 });
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task AssistantRefusesQuestionsOutsideStockMindWithoutLeakingIntoOtherWorkflows()
    {
        await using var app = await PasswordRecoveryTestHost.StartAsync();
        await using var scope = app.Services.CreateAsyncScope();
        var service = MakeService(scope.ServiceProvider, new AnswerFactory(), false);
        async Task<CustomerChatResponse> Ask(string question, long? conversation = null) =>
            await service.ChatAsync(new CustomerChatRequest { Message = question, ConversationId = conversation },
                null, "guest", "scope-test", [], default);

        var capital = await Ask("إيش عاصمة فلسطين؟");
        Assert.Equal(CustomerAIIntents.OutsideStockMind, capital.Intent);
        Assert.Contains("خارج نطاق StockMind", capital.Message);
        Assert.DoesNotContain("القدس", capital.Message);
        Assert.Empty(capital.Products);
        Assert.Empty(capital.Links!);
        Assert.Null(capital.NavigateUrl);

        var homework = await Ask("اشرحلي التمثيل الضوئي", capital.ConversationId);
        Assert.Equal(CustomerAIIntents.OutsideStockMind, homework.Intent);
        Assert.DoesNotContain("التمثيل", homework.Message);
        var english = await Ask("What is the capital of France?");
        Assert.Equal(CustomerAIIntents.OutsideStockMind, english.Intent);
        Assert.DoesNotContain("Paris", english.Message);

        var marketplace = await Ask("وديني على السوق", capital.ConversationId);
        Assert.Equal("/Market/Index", marketplace.NavigateUrl);
        var interrupted = await Ask("اشرحلي قانون الجاذبية", marketplace.ConversationId);
        Assert.Equal(CustomerAIIntents.OutsideStockMind, interrupted.Intent);

        var provider = new AnswerFactory { Answer = new { inScope = false } };
        service = MakeService(scope.ServiceProvider, provider, true);
        var unrelated = await Ask("اشرحلي قانون الجاذبية");
        Assert.True(provider.Called);
        Assert.Equal(CustomerAIIntents.OutsideStockMind, unrelated.Intent);
        Assert.DoesNotContain("الجاذبية", unrelated.Message);
        Assert.Empty(unrelated.Products);
    }

    [Fact]
    public async Task CopilotPreviewsAndConfirmsSellerChangesWithOwnershipAndUndo()
    {
        await using var app = await PasswordRecoveryTestHost.StartAsync();
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<StockMindDb>();
        var buyer = await db.Users.SingleAsync();
        var seller = NewUser("seller", "copilot-seller@example.invalid");
        var store = new SellerProfile { User = seller, StoreName = "Copilot store", VerificationStatus = "approved", BusinessCategory = "Electronics", City = "Amman" };
        var electronics = new Category { CategoryName = "Electronics", IsActive = true };
        var headphones = Offer(store, electronics, "Bluetooth headphones", "approved", 200);
        headphones.MinOrderQuantity = 5;
        headphones.Product.CreatedAt = DateTime.UtcNow.AddDays(-120);
        headphones.Product.Inventory!.UnitCost = 3;
        db.Add(headphones);
        await db.SaveChangesAsync();
        var service = MakeService(scope.ServiceProvider, new AnswerFactory(), false);
        async Task<CustomerChatResponse> Ask(string question, long? conversation = null) => await service.ChatAsync(new CustomerChatRequest { Message = question, ConversationId = conversation }, seller.UserId, "seller", "copilot-test", [], default);
        var draft = await Ask("ضيف 200 سماعة بلوتوث، سعر الجملة 8 دنانير");
        Assert.Equal("listing", draft.Proposal?.Kind);
        Assert.Equal(200, draft.Proposal!.Listing!.Quantity);
        Assert.Equal(8m, draft.Proposal.Listing.Price);
        Assert.False(draft.Proposal.Ready); // an uploaded product photo is required by the listing workflow
        Assert.Equal(1, await db.Products.CountAsync());
        var photoPath = Path.Combine(scope.ServiceProvider.GetRequiredService<IWebHostEnvironment>().ContentRootPath, "wwwroot", "catalog", "headphones.jpg");
        await using var photo = File.OpenRead(photoPath);
        var prepared = await service.ChatAsync(new CustomerChatRequest { Message = "هاي الصورة", ConversationId = draft.ConversationId,
            Image = new Microsoft.AspNetCore.Http.FormFile(photo, 0, photo.Length, "image", "headphones.jpg") }, seller.UserId, "seller", "copilot-test", [], default);
        Assert.True(prepared.Proposal?.Ready);
        Assert.Equal(1, await db.Products.CountAsync());
        await service.ApplyCopilotAsync(seller.UserId, prepared.MessageId, prepared.Proposal!, false, default);
        Assert.Equal(2, await db.Products.CountAsync());
        var created = await db.Products.SingleAsync(p => p.ProductId != headphones.ProductId);
        Assert.Equal("pending", created.ApprovalStatus);
        Assert.True(await db.ListingPhotos.AnyAsync(p => p.ProductId == created.ProductId));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ApplyCopilotAsync(seller.UserId, prepared.MessageId, prepared.Proposal!, false, default));
        var navigation = await Ask("وديني على صفحة المنتجات الراكدة");
        Assert.Equal("/Seller/Listings?status=slow", navigation.NavigateUrl);
        var quote = await Ask("شو رأيك أشتري 500 قطعة من Bluetooth headphones لعمّان قبل رمضان؟");
        Assert.Contains("Wait", quote.Message);
        var priced = await Ask("تكلفة القطعة 3 سعر البيع 8", quote.ConversationId);
        Assert.Contains("YYYY-MM-DD", priced.Message);
        var decision = await Ask(DateTime.UtcNow.AddDays(40).ToString("yyyy-MM-dd"), quote.ConversationId);
        Assert.Contains("الكمية المقترحة", decision.Message);
        Assert.Contains("Amman", decision.Message);
        Assert.Contains("الثقة بالتقدير", decision.Message);
        var priceAdvice = await Ask("بكم أبيع Bluetooth headphones؟");
        Assert.Contains("السعر المقترح", priceAdvice.Message);
        var localPrice = await Ask("سعرلي Bluetooth headphones سعر السوق 7");
        Assert.Contains("7.00", localPrice.Message);
        var warehouse = await Ask("عدّيت 40 كرتونة");
        Assert.Contains("منتج", warehouse.Message);
        var pack = await Ask("Bluetooth headphones", warehouse.ConversationId);
        Assert.Contains("كرتونة", pack.Message);
        var recount = await Ask("كل كرتونة فيها 5 قطع", warehouse.ConversationId);
        Assert.Equal(200, Assert.Single(recount.Proposal!.Changes).After);
        var partial = await Ask("ضيف 200 سماعة بلوتوث");
        var filled = await Ask("8", partial.ConversationId);
        Assert.Equal(8, filled.Proposal?.Listing?.Price);
        Assert.Equal(200, filled.Proposal?.Listing?.Quantity);
        Assert.False(string.IsNullOrWhiteSpace(filled.Proposal?.Listing?.Description));
        async Task<CustomerChatResponse> Buy(string text) => await service.ChatAsync(new CustomerChatRequest { Message = text }, buyer.UserId, "buyer", "copilot-test", [], default);
        Assert.Equal("/Cart/Index", (await Buy("وديني للسلة")).NavigateUrl);
        Assert.Equal("/Orders/Index", (await Buy("افتح طلباتي")).NavigateUrl);
        Assert.Contains("التوقيع", (await Buy("شو رسوم الشحن وكيف بأكد استلام الطلب؟")).Message);
        Assert.Empty((await Buy("بدي سماعات لحد 8 دنانير بالجملة بعمّان")).Products);
        var slow = await Ask("شو الراكد عندي؟");
        Assert.Contains("Bluetooth headphones", slow.Message);
        Assert.Contains("600", slow.Message);
        var discount = await Ask("نزّل سعر كل الفئة Electronics بنسبة 5%");
        Assert.Equal("price", discount.Proposal?.Kind);
        Assert.Equal(10, headphones.UnitPrice);
        Assert.Equal(9.5m, Assert.Single(discount.Proposal!.Changes).After);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ApplyCopilotAsync(buyer.UserId, discount.MessageId, discount.Proposal, false, default));
        await service.ApplyCopilotAsync(seller.UserId, discount.MessageId, discount.Proposal, false, default);
        Assert.Equal(9.5m, headphones.UnitPrice);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ApplyCopilotAsync(seller.UserId, discount.MessageId, discount.Proposal, false, default));
        await service.ApplyCopilotAsync(seller.UserId, discount.MessageId, discount.Proposal, true, default);
        Assert.Equal(10m, headphones.UnitPrice);
        var count = await Ask("عدّيت 40 قطعة Bluetooth headphones");
        Assert.Equal("stock", count.Proposal?.Kind);
        await service.ApplyCopilotAsync(seller.UserId, count.MessageId, count.Proposal!, false, default);
        Assert.Equal(40, headphones.Product.Inventory.AvailableQuantity);
        var shopping = await service.ChatAsync(new CustomerChatRequest { Message = "بدي سماعات لحد 10 دنانير بالجملة بعمّان" }, buyer.UserId, "buyer", "copilot-test", [], default);
        Assert.Contains(shopping.Products, p => p.ListingId == headphones.ListingId);
        var surplus = await Ask("اعرض الراكد Bluetooth headphones");
        Assert.Equal("surplus", surplus.Proposal?.Kind);
        await service.ApplyCopilotAsync(seller.UserId, surplus.MessageId, surplus.Proposal!, false, default);
        Assert.Equal("pending", headphones.Product.ApprovalStatus);
        Assert.Equal("draft", headphones.Status);
    }

    [Fact]
    public async Task AssistantUnderstandsBroadArabicRequestsAndKeepsPrivateFactsScoped()
    {
        await using var app = await PasswordRecoveryTestHost.StartAsync();
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<StockMindDb>();
        var buyer = await db.Users.SingleAsync();
        var seller = NewUser("seller", "seller-chat@example.invalid");
        var admin = NewUser("admin", "admin-chat@example.invalid");
        var store = new SellerProfile { User = seller, StoreName = "Public store", VerificationStatus = "approved", BusinessCategory = "Clothing" };
        var kitchen = new Category { CategoryName = "Home & Kitchen", IsActive = true };
        var clothing = new Category { CategoryName = "Clothing", IsActive = true };
        var cooker = Offer(store, kitchen, "Pressure cooker", "approved", 10);
        var dress = Offer(store, clothing, "Evening dress", "approved", 5);
        var pending = Offer(store, kitchen, "PRIVATE pending cooker", "pending", 999);
        db.AddRange(admin, cooker, dress, pending);
        await db.SaveChangesAsync();

        var sellerPurchase = new Order
        {
            BuyerId = seller.UserId, OrderNumber = "SM-seller-owned", OrderStatus = "shipped",
            ShippingName = "Seller shopper", ShippingCountry = "Jordan", ShippingCity = "Amman",
            ShippingAddress = "Test address", CreatedAt = DateTime.UtcNow
        };
        db.Orders.Add(sellerPurchase);
        await db.SaveChangesAsync();

        var provider = new AnswerFactory();
        var service = MakeService(scope.ServiceProvider, provider, false);
        async Task<CustomerChatResponse> Ask(string question, long? userId, string role, long? conversationId = null) =>
            await service.ChatAsync(new CustomerChatRequest { Message = question, ConversationId = conversationId }, userId, role, "test-guest", [], default);

        var wedding = await Ask("بدي اطلب طلبية عندي عرس شو ممكن اطلب", buyer.UserId, "buyer");
        Assert.Contains("مبروك", wedding.Message);
        Assert.Contains(wedding.Products, card => card.ListingId == dress.ListingId);
        var outing = await Ask("عندي طلعة مناسبة بدي تنسيق لبسة", buyer.UserId, "buyer");
        Assert.Contains("المناسبة", outing.Message);
        Assert.Contains(outing.Products, card => card.ListingId == dress.ListingId);
        var tracking = await Ask("تابع طلبي SM-seller-owned", seller.UserId, "seller");
        Assert.Contains("تم شحنه", tracking.Message);
        Assert.Contains(tracking.Links!, link => link.Url == $"/Orders/Track/{sellerPurchase.OrderId}");
        var forbiddenTracking = await Ask("تابع طلبي SM-seller-owned", buyer.UserId, "buyer");
        Assert.DoesNotContain("تم شحنه", forbiddenTracking.Message);
        Assert.DoesNotContain(forbiddenTracking.Links!, link => link.Url.Contains($"/Track/{sellerPurchase.OrderId}"));
        var tools = await Ask("شو بوفر المتجر عندكم ادوات؟", buyer.UserId, "buyer");
        Assert.Contains(tools.Products, card => card.ListingId == cooker.ListingId);
        Assert.DoesNotContain(tools.Products, card => card.ListingId == pending.ListingId);
        var inventory = await Ask("كم مخزوني؟", seller.UserId, "seller");
        Assert.Contains("1014", inventory.Message);
        Assert.Contains("PRIVATE pending cooker", inventory.Message);
        var sellerShopping = await Ask("بدي اشتري cooker", seller.UserId, "seller");
        Assert.Empty(sellerShopping.Products);
        var buyerInventory = await Ask("كم مخزوني؟", buyer.UserId, "buyer");
        Assert.DoesNotContain("PRIVATE pending cooker", buyerInventory.Message);
        var approvals = await Ask("كم منتج بانتظار الموافقة؟", admin.UserId, "admin");
        Assert.Contains("1", approvals.Message);
        Assert.Contains(approvals.Links!, link => link.Url == "/Admin/Products");
        var guest = await Ask("كم منتج بانتظار الموافقة؟", null, "admin");
        Assert.DoesNotContain(guest.Links!, link => link.Url.StartsWith("/Admin"));
        Assert.False(provider.Called);

        // A configured model only sees public catalog entries and account-appropriate features.
        provider.Answer = new { reply = "هاي خيارات مناسبة", listingIds = new[] { dress.ListingId, pending.ListingId, long.MaxValue }, featureKeys = new[] { "market", "approvals", "notAFeature" }, intent = "SHOPPING_RECOMMENDATION" };
        service = MakeService(scope.ServiceProvider, provider, true);
        var answer = await Ask("شو ممكن ألبس للعرس؟", buyer.UserId, "buyer", wedding.ConversationId);
        Assert.Single(answer.Products);
        Assert.Equal(dress.ListingId, answer.Products[0].ListingId);
        Assert.Single(answer.Links!);
        Assert.Equal("/Market/Index", answer.Links![0].Url);
        Assert.DoesNotContain("PRIVATE pending cooker", provider.Context);
        Assert.DoesNotContain("seller-chat@example.invalid", provider.Context);
        Assert.DoesNotContain("Product approvals", provider.Context);
        Assert.Contains("buyer", provider.Context);
        Assert.Contains("history", provider.Context);

        using var sellerClient = app.CreateClient();
        var sellerLogin = await sellerClient.GetStringAsync("/Account/Login?role=seller");
        var sellerToken = WebUtility.HtmlDecode(Regex.Match(sellerLogin, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);
        var signedInSeller = await sellerClient.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = seller.Email, ["Password"] = PasswordRecoveryTestHost.OldPassword,
            ["RequestedRole"] = "seller", ["__RequestVerificationToken"] = sellerToken
        }));
        Assert.Equal(HttpStatusCode.Redirect, signedInSeller.StatusCode);
        var forecastPage = await sellerClient.GetStringAsync($"/DemandForecast?productId={dress.Product.ProductId}");
        Assert.Contains("Sales, demand and available stock", forecastPage);
        var purchasePage = await sellerClient.GetStringAsync("/Purchase");
        Assert.Contains("Should I buy this new product?", purchasePage);
        var recommendationsPage = await sellerClient.GetStringAsync("/Surplus/Center");
        Assert.Contains("Bundle ideas", recommendationsPage);

        using var adminClient = app.CreateClient();
        var login = await adminClient.GetStringAsync("/Account/Login?role=admin");
        var token = WebUtility.HtmlDecode(Regex.Match(login, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);
        Assert.NotEmpty(token);
        var response = await adminClient.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = admin.Email, ["Password"] = PasswordRecoveryTestHost.OldPassword, ["RequestedRole"] = "admin", ["__RequestVerificationToken"] = token
        }));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        using var status = JsonDocument.Parse(await adminClient.GetStringAsync("/api/customer-ai/status"));
        Assert.Equal("admin", status.RootElement.GetProperty("role").GetString());
        var page = await adminClient.GetStringAsync("/Admin/Products");
        Assert.Single(Regex.Matches(page, "id=\"stockmind-ai-app\"").Cast<Match>());
        Assert.Contains("data-ai-suggestion=\"approvals\"", page);
    }

    private static CustomerAIService MakeService(IServiceProvider services, AnswerFactory factory, bool configured)
    {
        var options = Options.Create(new CustomerAIOptions());
        if (configured) options.Value.Gemini.ApiKey = "test-key";
        var client = new CustomerChatClient(factory, options);
        var db = services.GetRequiredService<StockMindDb>();
        var products = new CustomerProductSearchService(db, client, services.GetRequiredService<IWebHostEnvironment>(), services.GetRequiredService<ILogger<CustomerProductSearchService>>());
        return new CustomerAIService(db, client, services.GetRequiredService<FluxClient>(), products,
            services.GetRequiredService<CustomerAIStorageService>(), options, services.GetRequiredService<PayPalPaymentService>(), services.GetRequiredService<BusinessCalendar>());
    }

    private static User NewUser(string role, string email)
    {
        var user = new User { FullName = role, Email = email, Role = new Role { RoleName = role }, AccountStatus = "active", EmailVerified = true };
        user.PasswordHash = new PasswordHasher<User>().HashPassword(user, PasswordRecoveryTestHost.OldPassword);
        return user;
    }

    private static Listing Offer(SellerProfile store, Category category, string name, string approval, int units) => new()
    {
        Product = new Product { Seller = store, Category = category, ProductName = name, ProductCondition = "New", Status = "active", ApprovalStatus = approval,
            Inventory = new Inventory { AvailableQuantity = units } },
        UnitPrice = 10m, ListingQuantity = units, MinOrderQuantity = 1, SellingMethod = "regular", Status = "active"
    };

    private sealed class AnswerFactory : IHttpClientFactory
    {
        public bool Called { get; private set; }
        public object? Answer { get; set; }
        public string Context { get; private set; } = "";
        public HttpClient CreateClient(string name) => new(new AnswerHandler(this)) { BaseAddress = new Uri("https://example.invalid/") };

        private sealed class AnswerHandler(AnswerFactory factory) : HttpMessageHandler
        {
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                factory.Called = true;
                using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
                factory.Context = body.RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!;
                return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new { choices = new[] { new { message = new { content = JsonSerializer.Serialize(factory.Answer) } } } })
                };
            }
        }
    }
}
