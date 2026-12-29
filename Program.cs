using StockMind.Security;
using StockMind.Services;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StockMind.Data;
using StockMind.Models;
using StockMind.Models.Database;

var builder = WebApplication.CreateBuilder(args);
QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

if (builder.Configuration.GetValue<bool>("SitePreview"))
{
    builder.Services.AddControllersWithViews().ConfigureApplicationPartManager(parts =>
        parts.FeatureProviders.Add(new StockMind.Controllers.PreviewControllerFilter()));
    var preview = builder.Build();
    UseGitHubAssets(preview);
    UseGitHubAssets(preview, "/github-assets");
    preview.MapControllerRoute("preview-home", "", new { controller = "Preview", action = "Page" });
    preview.MapControllerRoute("preview-page", "{**path:regex(^[a-zA-Z0-9_/-]+[.]html$)}",
        new { controller = "Preview", action = "Page" });
    preview.Run();
    return;
}
builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
    options.Filters.Add<PendingSellerGate>();
    options.Filters.Add<StockMind.DatabaseBusyFilter>();
});
builder.Services.AddDistributedMemoryCache();
builder.Services.AddMemoryCache();
builder.Services.AddSession(options =>
{
    options.Cookie.Name = "StockMind.GuestCart";
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = builder.Environment.IsProduction() ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
    options.IdleTimeout = TimeSpan.FromDays(7);
});
builder.Services.AddScoped<AdminActivityInterceptor>();
builder.Services.AddDbContext<StockMindDb>((services, options) =>
    options.AddInterceptors(services.GetRequiredService<AdminActivityInterceptor>()).UseSqlServer(builder.Configuration.GetConnectionString("StockMind"),
        sql => sql.MigrationsHistoryTable("__StockMindMvc2MigrationsHistory")));
builder.Services.AddSingleton<BusinessCalendar>();
builder.Services.AddScoped<CommissionAccountingService>();
builder.Services.AddScoped<SellerPayoutService>();
builder.Services.Configure<OllamaOptions>(builder.Configuration.GetSection("Ollama"));
builder.Services.Configure<CustomerAIOptions>(builder.Configuration.GetSection("CustomerAI"));
builder.Services.AddScoped<SellerAiContextService>();
builder.Services.AddScoped<PurchaseEvidenceService>();
builder.Services.Configure<PurchaseDecisionOptions>(builder.Configuration.GetSection("PurchaseDecision"));
builder.Services.AddScoped<GeminiPurchaseExplanation>();
builder.Services.AddScoped<ProductPhotoFocus>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<DemandForecastService>();
builder.Services.Configure<DemandForecastOptions>(builder.Configuration.GetSection("DemandForecast"));
if (builder.Environment.IsDevelopment())
    builder.Services.AddHostedService<TestDelivery>();
builder.Services.AddSingleton<DemandForecastPdfService>();
builder.Services.AddSingleton<PurchaseAnalysisPdfService>();
builder.Services.AddHttpClient<LocalSellerAiService>(client =>
{
    var baseUrl = builder.Configuration["Ollama:BaseUrl"] ?? "http://127.0.0.1:11434/";
    if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri)
        || uri.Scheme != Uri.UriSchemeHttp || !uri.IsLoopback)
        throw new InvalidOperationException("Ollama:BaseUrl must point to a local HTTP endpoint.");
    client.BaseAddress = uri;
    client.Timeout = TimeSpan.FromSeconds(150);
});
builder.Services.AddHttpClient("customer-gemini", client =>
    client.BaseAddress = new Uri("https://generativelanguage.googleapis.com/v1beta/openai/"));
builder.Services.AddHttpClient("product-photo-focus", client =>
    client.BaseAddress = new Uri("https://generativelanguage.googleapis.com/v1beta/"));
builder.Services.AddHttpClient("customer-voice", client =>
{
    client.BaseAddress = new Uri("https://generativelanguage.googleapis.com/v1beta/");
    client.Timeout = TimeSpan.FromSeconds(30);
});
builder.Services.AddHttpClient("customer-nemotron", client =>
{
    var baseUrl = builder.Configuration["CustomerAI:Nemotron:BaseUrl"] ?? "https://integrate.api.nvidia.com/v1/";
    if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        throw new InvalidOperationException("CustomerAI Nemotron BaseUrl must be a valid HTTPS URL.");
    client.BaseAddress = uri;
});
builder.Services.AddHttpClient("customer-flux", client => client.Timeout = TimeSpan.FromSeconds(180));
builder.Services.AddSingleton<CustomerAIStorageService>();
builder.Services.AddScoped<CustomerChatClient>();
builder.Services.AddScoped<FluxClient>();
builder.Services.AddHttpClient("product-photo-model", client => client.Timeout = TimeSpan.FromSeconds(120));
builder.Services.AddSingleton<ProductPhotoEnhancer>();
builder.Services.AddScoped<CustomerProductSearchService>();
builder.Services.AddScoped<CustomerAIService>();
builder.Services.AddHttpClient<JoPaccPaymentService>(client =>
{
    var baseUrl = builder.Configuration["JoPacc:BaseUrl"]
        ?? "https://jpcjofsdev.apigw-az-eu.webmethods.io/";
    if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        throw new InvalidOperationException("JoPACC BaseUrl must be a valid HTTPS URL.");
    client.BaseAddress = uri;
    client.Timeout = TimeSpan.FromSeconds(30);
});
builder.Services.AddHttpClient<PayPalPaymentService>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(30);
});
builder.Services.AddHostedService<RevenueMaintenanceHostedService>();
builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
builder.Services.AddTransient<IPasswordResetEmailSender, SmtpPasswordResetEmailSender>();
builder.Services.AddDataProtection();
builder.Services.AddScoped<DatabaseIdentity>();
builder.Services.AddScoped<SellerApplicationCookieEvents>();
builder.Services.AddScoped<DeliveryCryptography>();
builder.Services.AddScoped<DeliveryReceiptPdf>();
builder.Services.AddTransient<IDeliveryEmailSender,SmtpPasswordResetEmailSender>();
builder.Services.AddTransient<IPayoutReceiptEmailSender, SmtpPasswordResetEmailSender>();
builder.Services.AddScoped<SellerPayoutReceiptPdf>();
builder.Services.AddHostedService<SellerPayoutReceiptWorker>();
builder.Services.AddHostedService<DeliveryMaintenance>();
builder.Services.PostConfigureAll<CookieAuthenticationOptions>(options => {
    if(builder.Environment.IsProduction())options.Cookie.SecurePolicy=CookieSecurePolicy.Always;
});
builder.Services.AddAntiforgery(options=>{
    options.Cookie.HttpOnly=true;
    options.Cookie.SecurePolicy=builder.Environment.IsProduction()?CookieSecurePolicy.Always:CookieSecurePolicy.SameAsRequest;
});
var authentication = builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.AccessDeniedPath = "/Account/Denied";
    options.Cookie.Name = "StockMind.Identity";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = false;
    options.EventsType = typeof(DatabaseIdentity);
});
authentication.AddCookie(PendingSellerAccess.Scheme, options =>
{
    options.Cookie.Name = PendingSellerAccess.Scheme;
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = false;
    options.EventsType = typeof(SellerApplicationCookieEvents);
});
if (builder.Environment.IsDevelopment())
    LocalGoogleClient.Load(builder.Configuration);
authentication.AddStockMindGoogle(builder.Configuration);
builder.Services.AddRateLimiter(options =>
{
    options.AddPolicy("delivery", context => RateLimitPartition.GetFixedWindowLimiter(
        context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 15, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    options.AddPolicy("delivery-public", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    options.RejectionStatusCode = 429;
    options.AddPolicy("product-photo", context => RateLimitPartition.GetFixedWindowLimiter(
        context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
            ?? context.Connection.RemoteIpAddress?.ToString() ?? "local",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 6, Window = TimeSpan.FromMinutes(1) }));
    options.AddPolicy("account", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "local",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
    options.AddPolicy("customer-ai-voice", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "local",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();
if (args is ["refresh-catalog-photos"])
{
    if (!app.Environment.IsDevelopment()) throw new InvalidOperationException("Local catalog photo refresh requires Development.");
    await using var scope = app.Services.CreateAsyncScope();
    var count = await CatalogPhotoRefresh.ApplyAsync(scope.ServiceProvider.GetRequiredService<StockMindDb>(), app.Environment.ContentRootPath);
    Console.WriteLine($"Updated photographs, names and descriptions for {count} catalog products.");
    return;
}
if (args is ["seed-marketplace"])
{
    if (!app.Environment.IsDevelopment()) throw new InvalidOperationException("Demo catalog seeding requires Development.");
    await using var scope = app.Services.CreateAsyncScope();
    var result = await MarketplaceDemoCatalog.CreateAsync(scope.ServiceProvider.GetRequiredService<StockMindDb>());
    Console.WriteLine($"Marketplace demo: added {result.Categories} categories and {result.Products} approved products.");
    return;
}
if (args is ["seed-accessories"])
{
    if (!app.Environment.IsDevelopment())
    {
        Console.Error.WriteLine("Accessory demo products can only be seeded in Development.");
        Environment.ExitCode = 1;
        return;
    }
    await using var scope = app.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<StockMindDb>();
    var sellerId = await db.Products.AsNoTracking()
        .Where(product => product.Status == "active" && product.ApprovalStatus == "approved"
            && product.Category.IsActive
            && (product.Category.CategoryName == "Accessories" || product.Category.CategoryName == "Bags & Accessories")
            && product.Seller.VerificationStatus == "approved" && product.Seller.User.AccountStatus == "active")
        .OrderBy(product => product.SellerId)
        .Select(product => (long?)product.SellerId)
        .FirstOrDefaultAsync();
    var moderatorId = await db.Users.AsNoTracking()
        .Where(user => user.Role.RoleName == "admin" && user.AccountStatus == "active")
        .OrderBy(user => user.UserId).Select(user => (long?)user.UserId).FirstOrDefaultAsync();
    if (sellerId is null || moderatorId is null)
    {
        Console.Error.WriteLine("An approved accessory store and active admin account are required.");
        Environment.ExitCode = 1;
        return;
    }

    var count = await AccessoryDemoCatalog.CreateAsync(db, sellerId.Value, product =>
    {
        var reviewedAt = DateTime.UtcNow;
        product.ApprovalStatus = "approved";
        product.Status = "active";
        product.ReviewedAt = reviewedAt;
        product.ReviewedByUserId = moderatorId.Value;
        product.RejectionReason = null;
        foreach (var listing in product.Listings)
        {
            listing.Status = "active";
            listing.PublishedAt = reviewedAt;
        }
        db.ModerationActions.Add(new ModerationAction
        {
            ModeratorUserId = moderatorId.Value,
            ProductId = product.ProductId,
            ActionType = "approve",
            Reason = "Approved for the local accessory marketplace demo.",
            CreatedAt = reviewedAt
        });
        db.Notifications.Add(new Notification
        {
            UserId = product.Seller.UserId,
            Title = "Product review",
            Body = $"{product.ProductName}: approved",
            NotificationType = "product",
            CreatedAt = reviewedAt
        });
    }, CancellationToken.None);
    Console.WriteLine(count switch
    {
        null => "Accessory demo catalog could not be created.",
        0 => "The selected accessory store already has its demo catalog.",
        _ => $"Created and approved {count} accessory products for seller {sellerId}."
    });
    Environment.ExitCode = count is null ? 1 : 0;
    return;
}
if(args is ["prepare-delivery"]){
    await using var scope=app.Services.CreateAsyncScope();
    var database=scope.ServiceProvider.GetRequiredService<StockMindDb>();
    const string migration="20261218140716_AddDeliveryReceipts";
    if(!(await database.Database.GetAppliedMigrationsAsync()).Contains(migration)){
        var migrator=Microsoft.EntityFrameworkCore.Infrastructure.AccessorExtensions.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>(database);
        var script=migrator.GenerateScript("20261216090000_EnforceSingleActivePasswordResetToken",migration);
        await database.Database.OpenConnectionAsync();
        try{
            foreach(var batch in System.Text.RegularExpressions.Regex.Split(script,@"^\s*GO\s*$",System.Text.RegularExpressions.RegexOptions.Multiline|System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                if(!string.IsNullOrWhiteSpace(batch))await database.Database.ExecuteSqlRawAsync(batch);
        }finally{await database.Database.CloseConnectionAsync();}
    }
    await database.Database.ExecuteSqlRawAsync(DeliveryEvidenceGuards.ReceiptTrigger);
    await database.Database.ExecuteSqlRawAsync(DeliveryEvidenceGuards.AuditTrigger);
    await database.Database.ExecuteSqlRawAsync(DeliveryEvidenceGuards.OrderTrigger);
    Console.WriteLine("Delivery receipt schema is ready. Other pending migrations were not applied.");
    return;
}
if (args is ["prepare-commission-payments"])
{
    await using var scope = app.Services.CreateAsyncScope();
    var database = scope.ServiceProvider.GetRequiredService<StockMindDb>();
    const string baseline = "20261218140716_AddDeliveryReceipts";
    const string migration = "20261222171429_AddSellerCommissionPayPalPayment";
    var applied = await database.Database.GetAppliedMigrationsAsync();
    if (!applied.Contains(migration, StringComparer.Ordinal))
    {
        var migrator = Microsoft.EntityFrameworkCore.Infrastructure.AccessorExtensions
            .GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>(database);
        var script = migrator.GenerateScript(baseline, migration);
        await database.Database.OpenConnectionAsync();
        try
        {
            foreach (var batch in System.Text.RegularExpressions.Regex.Split(script,
                         @"^\s*GO\s*$", System.Text.RegularExpressions.RegexOptions.Multiline
                             | System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                if (!string.IsNullOrWhiteSpace(batch)) await database.Database.ExecuteSqlRawAsync(batch);
        }
        finally { await database.Database.CloseConnectionAsync(); }
    }
    Console.WriteLine("PayPal commission payment storage is ready. No manual settlement entry is required.");
    return;
}
if (args is ["check-email"])
{
    await using var scope = app.Services.CreateAsyncScope();
    var sender = scope.ServiceProvider.GetRequiredService<IPasswordResetEmailSender>();
    var issue = await sender.CheckConnectionAsync(CancellationToken.None);
    Console.WriteLine(issue ?? "SMTP connected and authenticated. No message was sent.");
    Environment.ExitCode = issue is null ? 0 : 1;
    return;
}
if (args is ["send-test-email"])
{
    await using var scope = app.Services.CreateAsyncScope();
    var sender = scope.ServiceProvider.GetRequiredService<IPasswordResetEmailSender>();
    var issue = await sender.CheckConnectionAsync(CancellationToken.None);
    if (issue is not null)
    {
        Console.Error.WriteLine(issue);
        Environment.ExitCode = 1;
        return;
    }
    await sender.SendTestAsync(CancellationToken.None);
    Console.WriteLine("SMTP accepted a test email at the configured sender address. No reset link or token was sent.");
    return;
}
if (args is ["provision", var role, var email, var name])
{
    await using var scope = app.Services.CreateAsyncScope();
    await StockMind.Controllers.AccountController.Provision(scope.ServiceProvider, role, email, name);
    return;
}
if (args is ["reset-password", var existingEmail])
{
    await using var scope = app.Services.CreateAsyncScope();
    await StockMind.Controllers.AccountController.ResetPassword(scope.ServiceProvider, existingEmail);
    return;
}
if (args is ["prepare-outfit", var sellerEmail, var dressName])
{
    await using var scope = app.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<StockMindDb>();
    var dress = await db.Products.AsNoTracking().Where(p => p.Seller.User.Email == sellerEmail
            && p.ProductName == dressName && p.ApprovalStatus == "approved" && p.Status == "active")
        .Select(p => new { p.SellerId, p.ProductId }).SingleOrDefaultAsync();
    var location = dress is null ? null : await SellerOutfitExample.PrepareAsync(db, dress.SellerId, dress.ProductId);
    Console.WriteLine(location is null ? "No matching approved dress with usable stock and location."
        : $"Outfit example saved. /Surplus/Center?productId={dress!.ProductId}&locationId={location}");
    Environment.ExitCode = location is null ? 1 : 0;
    return;
}
if (app.Environment.IsDevelopment())
{
    await using var verificationScope = app.Services.CreateAsyncScope();
    var verificationDb = verificationScope.ServiceProvider.GetRequiredService<StockMindDb>();
    // Additive only: existing seller approval and business records are not changed.
    await verificationDb.Database.ExecuteSqlRawAsync(StockMind.Migrations.AddSellerVerification.PrepareSql);
}
if (app.Environment.IsDevelopment() && app.Configuration.GetValue<bool>("GoogleAccountSchema:Prepare"))
{
    await using var scope = app.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<StockMindDb>();
    try
    {
        await db.Database.ExecuteSqlRawAsync(StockMind.Migrations.AddGoogleAccountLinks.CreateTableSql);
        app.Logger.LogInformation("Google account storage is ready.");
    }
    catch (Microsoft.Data.SqlClient.SqlException ex)
    {
        app.Logger.LogWarning(ex, "Google account storage could not be prepared. Apply the Google account migration before enabling sign-in.");
    }
}
if (app.Environment.IsDevelopment())
{
    await using var scope = app.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<StockMindDb>();
    try
    {
        var updated = await RecommendationDemo.NormalizeLegacyNamesAsync(db);
        if (updated > 0) app.Logger.LogInformation("Updated names for {ProductCount} preloaded products.", updated);
    }
    catch (Microsoft.Data.SqlClient.SqlException ex)
    {
        app.Logger.LogWarning(ex, "Preloaded product names could not be updated.");
    }
}
if (!app.Environment.IsDevelopment()) app.UseExceptionHandler("/Home/Error");
if(app.Environment.IsProduction()) { app.UseHsts(); app.UseHttpsRedirection(); }
app.Use(async (context,next) => {
    context.Response.Headers["X-Content-Type-Options"]="nosniff";
    context.Response.Headers["Referrer-Policy"]="same-origin";
    context.Response.Headers["X-Frame-Options"]="DENY";
    if(context.Request.Path.StartsWithSegments("/Delivery")||context.Request.Path.StartsWithSegments("/Verify")){
        var nonce=Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24));
        context.Items["DeliveryCspNonce"]=nonce;
        var confirmationPath = context.Request.Path.Value?.TrimEnd('/');
        var popup = string.Equals(confirmationPath, "/Delivery/Confirm", StringComparison.OrdinalIgnoreCase)
            && bool.TryParse(context.Request.Query["popup"].ToString(), out var popupRequested) && popupRequested;
        if(popup)context.Response.Headers["X-Frame-Options"]="SAMEORIGIN";
        context.Response.Headers["Content-Security-Policy"]=$"default-src 'self'; script-src 'self' 'nonce-{nonce}'; style-src 'self' 'unsafe-inline' https://cdnjs.cloudflare.com https://cdn.jsdelivr.net https://fonts.googleapis.com; font-src 'self' data: https://cdnjs.cloudflare.com https://cdn.jsdelivr.net https://fonts.gstatic.com; img-src 'self' data:; connect-src 'self'; frame-ancestors {(popup?"'self'":"'none'")}; base-uri 'self'; form-action 'self'; object-src 'none'";
        context.Response.Headers.CacheControl="no-store";
        context.Response.Headers["Referrer-Policy"]="no-referrer";
    }
    await next();
});
app.UseStatusCodePagesWithReExecute("/Home/Status", "?code={0}");
UseGitHubAssets(app, "/github-assets");
app.UseStaticFiles();
app.UseRouting();
app.UseSession();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
var originalRoutes = new Dictionary<string, string>
{
    ["/Buyer"] = "/Buyer/Index",
    ["/Market"] = "/Market/Index",
    ["/Cart"] = "/Cart/Index",
    ["/Orders"] = "/Orders/Index",
    ["/Seller"] = "/Seller/Index",
    ["/Admin"] = "/Admin/Index",
    ["/Settings"] = "/Settings/Index",
    ["/Profile"] = "/Profile/Index",
    ["/home/index.html"] = "/Home/Index",
    ["/home/about.html"] = "/Home/About",
    ["/home/policies.html"] = "/Home/Policies",
    ["/home/help.html"] = "/Home/Help",
    ["/home/contact.html"] = "/Home/Contact",
    ["/home/feedback.html"] = "/Home/Feedback",
    ["/login/login.html"] = "/Account/Login",
    ["/login/signup.html"] = "/Account/Register",
    ["/buyer-dashboard/dashboard.html"] = "/Buyer/Index",
    ["/category/category.html"] = "/Market/Index",
    ["/favorite/favorite.html"] = "/Market/Favorites",
    ["/cart/cart.html"] = "/Cart/Index",
    ["/checkout/checkout.html"] = "/Cart/Checkout",
    ["/profile/profile.html"] = "/Profile/Edit",
    ["/settings/settings.html"] = "/Settings/Index",
    ["/admin/dashboard/dashboard.html"] = "/Admin/Index",
    ["/admin/products/products.html"] = "/Admin/Products",
    ["/admin/users/users.html"] = "/Admin/Users",
    ["/admin/sellers/sellers.html"] = "/Admin/Sellers",
    ["/admin/settings/settings.html"] = "/Admin/Settings",
    ["/admin/messages/messages.html"] = "/Admin/Messages",
    ["/admin/orders/orders.html"] = "/Orders/AdminList",
    ["/admin/profile/profile.html"] = "/Profile/Index",
    ["/seller/stockmind_seller_center/dashboard.html"] = "/Seller/Index",
    ["/seller/stockmind_seller_center/seller-orders.html"] = "/Seller/Sales",
    ["/seller/stockmind_seller_center/inventory.html"] = "/Seller/Listings",
    ["/seller/stockmind_seller_center/marketplace.html"] = "/Seller/Listings",
    ["/seller/stockmind_seller_center/add-product.html"] = "/Seller/Edit",
    ["/seller/stockmind_seller_center/ai-tools.html"] = "/Seller/Tools",
    ["/seller/stockmind_seller_center/ai-advisor.html"] = "/Purchase/Index",
    ["/seller/stockmind_seller_center/recommendations.html"] = "/Surplus/Index",
    ["/seller/stockmind_seller_center/subscription.html"] = "/Seller/Plans",
    ["/seller/stockmind_seller_center/subscription-payment.html"] = "/Seller/PlanCheckout",
    ["/seller/stockmind_seller_center/subscription-confirmation.html"] = "/Seller/Plans",
    ["/seller/stockmind_seller_center/store-profile.html"] = "/Seller/StoreProfile"
};
foreach (var (original, destination) in originalRoutes)
    app.MapGet(original, (HttpRequest request) => Results.Redirect(destination + request.QueryString, permanent: true));


app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
app.Run();

static void UseGitHubAssets(WebApplication app, PathString requestPath = default)
{
    var types = new Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider();
    types.Mappings[".avif"] = "image/avif";
    app.UseStaticFiles(new StaticFileOptions
    {
        RequestPath = requestPath,
        FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(
            Path.Combine(app.Environment.ContentRootPath, "PreviewAssets")),
        ContentTypeProvider = types
    });
}

public partial class Program { }
