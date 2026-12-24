using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;
using StockMind.Data;
using StockMind.Models;
using StockMind.Models.Database;
using StockMind.Services;
using Xunit;
namespace StockMind.PasswordRecovery.Tests;

internal sealed class FakeDeliveryEmailSender : IDeliveryEmailSender
{
    public List<string> Bodies {get;}=[];
    public Task SendDeliveryAsync(string recipient,string subject,string body,CancellationToken ct){Bodies.Add(body);return Task.CompletedTask;}
}
public sealed class DeliveryTests
{
    private static DeliveryCryptography Crypto()
    {
        using var key=ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> {
            ["DeliverySignature:PrivateKey"]=Convert.ToBase64String(key.ExportPkcs8PrivateKey()),
            ["DeliverySignature:KeyId"]="unit",["DeliverySignature:OtpPepper"]=Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))}).Build();
        return new(config,new EphemeralDataProtectionProvider());
    }
    [Fact]public void OtpExpiryAttemptLockConsumptionAndSaltAreEnforced()
    {
        var c=Crypto();var now=DateTime.UtcNow;
        var o=new DeliveryOtp{ReceiptId=1,UserId=2,Salt=RandomNumberGenerator.GetBytes(32),ExpiresAtUtc=now.AddMinutes(10)};
        o.CodeHash=c.OtpHash("123456",o.Salt,1,2);
        Assert.True(c.OtpMatches(o,"123456",now));Assert.False(c.OtpMatches(o,"654321",now));
        Assert.False(c.OtpMatches(o,"123456",now.AddMinutes(11)));
        o.Attempts=3;Assert.False(c.OtpMatches(o,"123456",now));o.Attempts=0;
        o.ConsumedAtUtc=now;Assert.False(c.OtpMatches(o,"123456",now));
        Assert.NotEqual(o.CodeHash,c.OtpHash("123456",RandomNumberGenerator.GetBytes(32),1,2));
    }
    [Fact]public void EvidenceCanonicalizationEncryptionAndTamperDetectionWork()
    {
        var c=Crypto();var now=DateTime.UtcNow;var bytes=Image();
        var d=new DeliveryDocument(1,1,2,"SM-test",3,[4],[new(5,4,"Item",2,null,3m,6m)],"nonce",now,"ip","agent",null,null,"received");
        var original=DeliveryCryptography.Canonical(d);
        Assert.Equal(original,DeliveryCryptography.Canonical(System.Text.Json.JsonSerializer.Deserialize<DeliveryDocument>(original)!));
        var json=DeliveryCryptography.Canonical(d);var hash=DeliveryCryptography.EvidenceHash(json,bytes);
        var r=new DeliveryReceipt{Id=1,OrderId=2,BuyerId=3,SellerId=4,Status="Signed",SignedAtUtc=now,VerificationCode="nonce",
            IpAddress="ip",UserAgent="agent",DocumentJson=json,DocumentHash=Convert.ToHexString(hash),
            SignatureImage=c.Encrypt(bytes),SigningKeyId="unit",ServerSignature=c.SignHash(hash)};
        Assert.NotEqual(bytes,r.SignatureImage);Assert.True(c.Verify(r));
        r.DocumentJson=json.Replace("Item","Changed");Assert.False(c.Verify(r));
        r.DocumentJson=json;r.IpAddress="tampered";Assert.False(c.Verify(r));
        Assert.Throws<ArgumentException>(()=>DeliveryCryptography.CleanPng("data:image/png;base64,aaaa"));
        using var blank=new SKBitmap(400,140);using(var canvas=new SKCanvas(blank))canvas.Clear(SKColors.White);
        using var image=SKImage.FromBitmap(blank);using var png=image.Encode(SKEncodedImageFormat.Png,100);
        Assert.Throws<ArgumentException>(()=>DeliveryCryptography.CleanPng("data:image/png;base64,"+Convert.ToBase64String(png.ToArray())));
    }
    [Theory]
    [InlineData("buyer")]
    [InlineData("seller")]
    public async Task BuyerOtpSigningIsSingleUsePrivateAndImmutable(string purchasingRole)
    {
        await using var app=await PasswordRecoveryTestHost.StartAsync();
        var orderId=await Seed(app);
        long paymentId;
        await using(var scope=app.Services.CreateAsyncScope()){
            var db=scope.ServiceProvider.GetRequiredService<StockMindDb>();
            var purchaser=await db.Users.SingleAsync(u=>u.Email==PasswordRecoveryTestHost.Email);
            if(purchasingRole=="seller"){
                var merchant=await db.Users.Include(u=>u.Role).SingleAsync(u=>u.Email=="merchant@example.invalid");
                purchaser.Role=merchant.Role;
                db.SellerProfiles.Add(new(){User=purchaser,StoreName="Purchaser store",VerificationStatus="approved",BusinessCategory="Clothing"});
            }
            var payment=new Payment{OrderId=orderId,UserId=purchaser.UserId,Amount=10m,Currency="JOD",PaymentMethod="cash_on_delivery",PaymentStatus="paid",PaidAt=DateTime.UtcNow,CreatedAt=DateTime.UtcNow};
            db.Payments.Add(payment);await db.SaveChangesAsync();paymentId=payment.PaymentId;
        }
        await Login(app.Client,PasswordRecoveryTestHost.Email,purchasingRole);
        if(purchasingRole=="seller"){
            var dashboard=await app.Client.GetStringAsync("/Seller/Index");
            Assert.Contains("href=\"/Orders/Index\"",dashboard);
        }
        var invoices=await app.Client.GetStringAsync("/Invoices");
        Assert.Contains($"/Invoices/Details/{paymentId}",invoices);
        var invoice=await app.Client.GetStringAsync($"/Invoices/Details/{paymentId}");
        Assert.Contains("PRIVATE-ADDRESS",invoice);
        var url="/Delivery/Confirm?orderId="+orderId;
        var tracking=await app.Client.GetStringAsync("/Orders/Track/"+orderId);
        Assert.Contains($"/Invoices/Details/{paymentId}",tracking);
        Assert.Contains("href=\"/Delivery/Confirm?orderId="+orderId+"\"",tracking);
        Assert.Contains("data-delivery-popup",tracking);
        var popupLink=Regex.Match(tracking,"data-popup-url=\"([^\"]+)\"");
        Assert.True(popupLink.Success);
        using(var popup=await app.Client.GetAsync(WebUtility.HtmlDecode(popupLink.Groups[1].Value))){
            Assert.Equal(HttpStatusCode.OK,popup.StatusCode);
            Assert.Contains("frame-ancestors 'self'",popup.Headers.GetValues("Content-Security-Policy").Single());
            Assert.Equal("SAMEORIGIN",popup.Headers.GetValues("X-Frame-Options").Single());
            Assert.Contains("delivery-popup-body",await popup.Content.ReadAsStringAsync());
        }
        foreach(var popupValue in new[]{"True","TRUE"}){
            using var popup=await app.Client.GetAsync(url+"&popup="+popupValue);
            Assert.Equal(HttpStatusCode.OK,popup.StatusCode);
            Assert.Equal("SAMEORIGIN",popup.Headers.GetValues("X-Frame-Options").Single());
            Assert.Contains("frame-ancestors 'self'",popup.Headers.GetValues("Content-Security-Policy").Single());
        }
        using(var popup=await app.Client.GetAsync(url+"&popup=true")){
            Assert.Equal(HttpStatusCode.OK,popup.StatusCode);
            Assert.Contains("frame-ancestors 'self'",popup.Headers.GetValues("Content-Security-Policy").Single());
            Assert.Equal("SAMEORIGIN",popup.Headers.GetValues("X-Frame-Options").Single());
            var html=await popup.Content.ReadAsStringAsync();Assert.Contains("delivery-popup-body",html);
            Assert.Contains("name=\"popup\" value=\"true\"",html);
            var policy=popup.Headers.GetValues("Content-Security-Policy").Single();
            var nonce=Regex.Match(policy,@"'nonce-([^']+)'").Groups[1].Value;
            Assert.NotEmpty(nonce);
            foreach(Match script in Regex.Matches(html,@"<script\b(?![^>]*\bsrc=)[^>]*>",RegexOptions.IgnoreCase))
                Assert.Contains($"nonce=\"{nonce}\"",script.Value);
        }
        using(var page=await app.Client.GetAsync(url)){
            Assert.Contains("script-src 'self' 'nonce-",page.Headers.GetValues("Content-Security-Policy").Single());
            Assert.Equal("DENY",page.Headers.GetValues("X-Frame-Options").Single());
            Assert.Contains("frame-ancestors 'none'",page.Headers.GetValues("Content-Security-Policy").Single());
            Assert.True(page.Headers.CacheControl?.NoStore);
            Assert.Contains("nonce=",await page.Content.ReadAsStringAsync());
        }
        using(var other=await app.Client.GetAsync("/Delivery/Confirm?orderId="+(orderId+999)))Assert.Equal(HttpStatusCode.NotFound,other.StatusCode);
        using(var missing=await app.Client.PostAsync("/Delivery/SendOtp",Form(("orderId",orderId.ToString()))))Assert.Equal(HttpStatusCode.BadRequest,missing.StatusCode);
        var csrf=await Csrf(app.Client,url);
        using(var response=await app.Client.PostAsync("/Delivery/SendOtp",Form(("orderId",orderId.ToString()),("popup","true"),("__RequestVerificationToken",csrf)))){
            Assert.Equal(HttpStatusCode.Redirect,response.StatusCode);Assert.Contains("popup=true",response.Headers.Location!.OriginalString);
        }
        Assert.Single(app.DeliveryMail.Bodies);
        using(var response=await app.Client.PostAsync("/Delivery/SendOtp",Form(("orderId",orderId.ToString()),("__RequestVerificationToken",csrf))))Assert.Equal(HttpStatusCode.Redirect,response.StatusCode);
        Assert.Single(app.DeliveryMail.Bodies);
        var code=Regex.Match(app.DeliveryMail.Bodies[0],@"\b\d{6}\b").Value;Assert.Equal(6,code.Length);
        using(var response=await app.Client.PostAsync("/Delivery/VerifyOtp",Form(("orderId",orderId.ToString()),("code",code),("popup","true"),("__RequestVerificationToken",csrf)))){
            Assert.Equal(HttpStatusCode.Redirect,response.StatusCode);Assert.Contains("popup=true",response.Headers.Location!.OriginalString);
        }
        var signPage=await app.Client.GetStringAsync(url+"&popup=true");Assert.Contains("data-delivery-sign",signPage);
        using(var second=app.CreateClient()){
            await Login(second,PasswordRecoveryTestHost.Email,purchasingRole);var token=await Csrf(second,url);
            await second.PostAsync("/Delivery/Sign",Form(("orderId",orderId.ToString()),("received","true"),("signatureImage",DataImage()),("__RequestVerificationToken",token)));
            await using var scope=app.Services.CreateAsyncScope();Assert.NotEqual("Signed",(await scope.ServiceProvider.GetRequiredService<StockMindDb>().DeliveryReceipts.SingleAsync()).Status);
        }
        var body=Form(("orderId",orderId.ToString()),("received","true"),("signatureImage",DataImage()),("__RequestVerificationToken",csrf));
        using(var response=await app.Client.PostAsync("/Delivery/Sign",body))Assert.Equal(HttpStatusCode.Redirect,response.StatusCode);
        long receiptId;
        await using(var scope=app.Services.CreateAsyncScope()){
            var db=scope.ServiceProvider.GetRequiredService<StockMindDb>();var r=await db.DeliveryReceipts.SingleAsync();receiptId=r.Id;
            Assert.Equal("Signed",r.Status);Assert.True(scope.ServiceProvider.GetRequiredService<DeliveryCryptography>().Verify(r));
            Assert.Equal(purchasingRole,(await db.DeliveryAuditLogs.SingleAsync(a=>a.ReceiptId==r.Id&&a.Action=="Signed")).ActorRole);
            Assert.Single(await db.DeliveryOtps.Where(o=>o.TokenUsedAtUtc!=null).ToListAsync());
            r.IpAddress="modified";await Assert.ThrowsAsync<InvalidOperationException>(()=>db.SaveChangesAsync());
        }
        await using(var scope=app.Services.CreateAsyncScope()){
            var db=scope.ServiceProvider.GetRequiredService<StockMindDb>();
            await Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(()=>db.Database.ExecuteSqlRawAsync("UPDATE DeliveryReceipts SET IpAddress='modified' WHERE Id={0}",receiptId));
            await Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(()=>db.Database.ExecuteSqlRawAsync("UPDATE Orders SET OrderStatus='processing' WHERE OrderID={0}",orderId));
        }
        await app.Client.PostAsync("/Delivery/Sign",Form(("orderId",orderId.ToString()),("received","true"),("signatureImage",DataImage()),("__RequestVerificationToken",csrf)));
        await using(var scope=app.Services.CreateAsyncScope()){Assert.Equal(1,await scope.ServiceProvider.GetRequiredService<StockMindDb>().DeliveryAuditLogs.CountAsync(a=>a.Action=="Signed"));}
        using(var pdf=await app.Client.GetAsync("/Delivery/Download?id="+receiptId)){Assert.True(pdf.StatusCode==HttpStatusCode.OK,string.Join("\n",app.Logs.Entries.TakeLast(8)));Assert.Equal("application/pdf",pdf.Content.Headers.ContentType!.MediaType);}
        using var seller=app.CreateClient();await Login(seller,"merchant@example.invalid","seller");
        using(var forbidden=await seller.GetAsync($"/Invoices/Details/{paymentId}"))Assert.Equal(HttpStatusCode.NotFound,forbidden.StatusCode);
        using(var forbidden=await seller.GetAsync("/Delivery/Download?id="+receiptId))Assert.Equal(HttpStatusCode.NotFound,forbidden.StatusCode);
        using(var forbidden=await seller.GetAsync("/Delivery/Signature?id="+receiptId))Assert.NotEqual(HttpStatusCode.OK,forbidden.StatusCode);
        var safe=await seller.GetStringAsync("/Delivery/SellerProof?orderId="+orderId);
        Assert.DoesNotContain("PRIVATE-ADDRESS",safe);Assert.DoesNotContain(PasswordRecoveryTestHost.Email,safe);Assert.DoesNotContain("PRIVATE-PHONE",safe);
        Assert.DoesNotContain("data:image/png",safe);
        using(var forbidden=await seller.GetAsync("/Delivery/Confirm?orderId="+orderId))Assert.NotEqual(HttpStatusCode.OK,forbidden.StatusCode);
        await using(var scope=app.Services.CreateAsyncScope()){
            var db=scope.ServiceProvider.GetRequiredService<StockMindDb>();var r=await db.DeliveryReceipts.SingleAsync();
            using var anonymous=app.CreateClient();var verification=await anonymous.GetStringAsync("/Verify/"+r.VerificationCode);
            Assert.Contains("Valid receipt",verification);Assert.DoesNotContain("Gloves",verification);
            Assert.DoesNotContain("PRIVATE-ADDRESS",verification);Assert.DoesNotContain(PasswordRecoveryTestHost.Email,verification);
            await Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(()=>db.Database.ExecuteSqlRawAsync("DELETE FROM DeliveryAuditLogs WHERE ReceiptId={0}",receiptId));
            using var admin=app.CreateClient();await Login(admin,"admin@example.invalid","admin");
            var token=await Csrf(admin,"/Delivery/Evidence?id="+receiptId);
            using(var checkedReceipt=await admin.PostAsync("/Delivery/Integrity",Form(("id",receiptId.ToString()),("__RequestVerificationToken",token))))
                Assert.Equal(HttpStatusCode.Redirect,checkedReceipt.StatusCode);
            var evidence=await admin.GetStringAsync("/Delivery/Evidence?id="+receiptId);Assert.Contains("VALID",evidence);
            await admin.PostAsync("/Delivery/Cancel",Form(("id",receiptId.ToString()),("reason","Test correction"),("__RequestVerificationToken",token)));
            verification=await anonymous.GetStringAsync("/Verify/"+r.VerificationCode);Assert.Contains("Invalid receipt",verification);
        }
    }
    [Fact]public async Task ThreeWrongCodesLockOtpAndAdminMediatesIssues()
    {
        await using var app=await PasswordRecoveryTestHost.StartAsync();var orderId=await Seed(app);
        await Login(app.Client,PasswordRecoveryTestHost.Email,"buyer");
        var csrf=await Csrf(app.Client,"/Delivery/Confirm?orderId="+orderId);
        await app.Client.PostAsync("/Delivery/SendOtp",Form(("orderId",orderId.ToString()),("__RequestVerificationToken",csrf)));
        var code=Regex.Match(app.DeliveryMail.Bodies.Single(),@"\b\d{6}\b").Value;
        var wrong=code=="000000"?"111111":"000000";
        for(var i=0;i<3;i++)await app.Client.PostAsync("/Delivery/VerifyOtp",Form(("orderId",orderId.ToString()),("code",wrong),("__RequestVerificationToken",csrf)));
        await app.Client.PostAsync("/Delivery/VerifyOtp",Form(("orderId",orderId.ToString()),("code",code),("__RequestVerificationToken",csrf)));
        await using(var scope=app.Services.CreateAsyncScope()){
            var otp=await scope.ServiceProvider.GetRequiredService<StockMindDb>().DeliveryOtps.SingleAsync();
            Assert.Equal(3,otp.Attempts);Assert.Null(otp.TokenHash);
        }
        await app.Client.PostAsync("/Delivery/ReportIssue",Form(("orderId",orderId.ToString()),("message","PRIVATE-BUYER-ISSUE"),("__RequestVerificationToken",csrf)));
        long issueId;
        await using(var scope=app.Services.CreateAsyncScope()){
            var db=scope.ServiceProvider.GetRequiredService<StockMindDb>();
            issueId=(await db.DeliveryIssues.SingleAsync()).Id;
            Assert.Equal("Disputed",(await db.DeliveryReceipts.SingleAsync()).Status);
        }
        using var seller=app.CreateClient();await Login(seller,"merchant@example.invalid","seller");
        var safe=await seller.GetStringAsync("/Delivery/SellerProof?orderId="+orderId);Assert.DoesNotContain("PRIVATE-BUYER-ISSUE",safe);
        var sellerToken=await Csrf(seller,"/Account/ForgotPassword");
        using(var forbidden=await seller.PostAsync("/Delivery/SellerReply",Form(("issueId",issueId.ToString()),("message","unauthorized"),("__RequestVerificationToken",sellerToken))))
            Assert.Equal(HttpStatusCode.NotFound,forbidden.StatusCode);
    }
    [Fact]public async Task RateLimitIsEnforced()
    {
        await using var app=await PasswordRecoveryTestHost.StartAsync();await Login(app.Client,PasswordRecoveryTestHost.Email,"buyer");
        var token=await Csrf(app.Client,"/Account/ForgotPassword");
        HttpStatusCode result=0;
        for(var i=0;i<16;i++){using var response=await app.Client.PostAsync("/Delivery/SendOtp",Form(("orderId","9999"),("__RequestVerificationToken",token)));result=response.StatusCode;}
        Assert.Equal(HttpStatusCode.TooManyRequests,result);
    }
    private static byte[] Image()
    {
        using var bitmap=new SKBitmap(400,140);using(var canvas=new SKCanvas(bitmap)){canvas.Clear(SKColors.White);using var paint=new SKPaint{Color=SKColors.Black,StrokeWidth=4};canvas.DrawLine(20,100,250,30,paint);}
        using var image=SKImage.FromBitmap(bitmap);using var png=image.Encode(SKEncodedImageFormat.Png,100);return png.ToArray();
    }
    private static string DataImage()=>"data:image/png;base64,"+Convert.ToBase64String(Image());
    private static FormUrlEncodedContent Form(params (string,string)[] fields)=>new(fields.Select(f=>new KeyValuePair<string,string>(f.Item1,f.Item2)));
    private static async Task<string> Csrf(HttpClient client,string path)
    {
        var html=await client.GetStringAsync(path);var match=Regex.Match(html,"name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
        Assert.True(match.Success);return WebUtility.HtmlDecode(match.Groups[1].Value);
    }
    private static async Task Login(HttpClient client,string address,string role)
    {
        var token=await Csrf(client,"/Account/Login?role="+role);
        using var response=await client.PostAsync("/Account/Login",Form(("Email",address),("Password",PasswordRecoveryTestHost.OldPassword),("RequestedRole",role),("__RequestVerificationToken",token)));
        Assert.Equal(HttpStatusCode.Redirect,response.StatusCode);
    }
    private static async Task<long> Seed(PasswordRecoveryTestHost app)
    {
        await using var scope=app.Services.CreateAsyncScope();var db=scope.ServiceProvider.GetRequiredService<StockMindDb>();
        var buyer=await db.Users.SingleAsync();
        var admin=new User{FullName="Admin",Email="admin@example.invalid",Role=new Role{RoleName="admin"},AccountStatus="active",EmailVerified=true};
        admin.PasswordHash=new PasswordHasher<User>().HashPassword(admin,PasswordRecoveryTestHost.OldPassword);db.Users.Add(admin);
        var seller=new User{FullName="Merchant",Email="merchant@example.invalid",Role=new Role{RoleName="seller"},AccountStatus="active",EmailVerified=true};
        seller.PasswordHash=new PasswordHasher<User>().HashPassword(seller,PasswordRecoveryTestHost.OldPassword);
        var profile=new SellerProfile{User=seller,StoreName="Store",VerificationStatus="approved"};
        var product=new Product{Seller=profile,Category=new Category{CategoryName="Clothing",IsActive=true},ProductName="Gloves",ProductCondition="New",Status="active",ApprovalStatus="approved"};
        var listing=new Listing{Product=product,SellingMethod="regular",UnitPrice=5m,ListingQuantity=10,MinOrderQuantity=1,Status="active"};
        var order=new Order{Buyer=buyer,OrderNumber="SM-TEST",OrderStatus="delivered",ShippingName="PRIVATE-BUYER",ShippingPhone="PRIVATE-PHONE",
            ShippingAddress="PRIVATE-ADDRESS",ShippingCity="Amman",ShippingCountry="Jordan",
            OrderItems=[new OrderItem{Listing=listing,Seller=profile,ProductNameSnapshot="Gloves",SellingMethodSnapshot="regular",Quantity=2,UnitPrice=5m,LineTotal=10m}]};
        db.Orders.Add(order);await db.SaveChangesAsync();return order.OrderId;
    }
}
