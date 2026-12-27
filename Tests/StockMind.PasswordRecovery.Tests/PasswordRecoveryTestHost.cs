using System.Collections.Concurrent;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using StockMind.Data;
using StockMind.Models.Database;
using StockMind.Services;
using Xunit;
using Microsoft.AspNetCore.Authentication;

namespace StockMind.PasswordRecovery.Tests;

internal sealed class PasswordRecoveryTestHost : IAsyncDisposable
{
    public const string Email = "recovery-test@example.invalid";
    public const string OldPassword = "Old-password-123";
    public const string NewPassword = "New-password-456";

    private readonly string databaseName = $"StockMindPasswordRecoveryTests_{Guid.NewGuid():N}";
    private readonly string masterConnectionString;
    private readonly string testConnectionString;
    private readonly RecoveryWebApplicationFactory factory;
    private readonly bool useKestrel;
    private bool databaseCreated;

    private PasswordRecoveryTestHost(bool useKestrel, bool enableGoogle)
    {
        this.useKestrel = useKestrel;
        var master = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder
        {
            DataSource = @"(localdb)\MSSQLLocalDB",
            InitialCatalog = "master",
            IntegratedSecurity = true,
            TrustServerCertificate = true,
            ConnectTimeout = 30
        };
        masterConnectionString = master.ConnectionString;
        var test = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(master.ConnectionString)
        {
            InitialCatalog = databaseName
        };
        testConnectionString = test.ConnectionString;
        EmailSender = new FakePasswordResetEmailSender();
        Logs = new CapturedLogs();
        factory = new RecoveryWebApplicationFactory(testConnectionString, EmailSender, Logs, enableGoogle);
        if (useKestrel) factory.UseKestrel(0);
    }

    public HttpClient Client { get; private set; } = null!;
    public IServiceProvider Services => factory.Services;
    public HttpClient CreateClient()
    {
        var options = new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true };
        if (useKestrel)
        {
            var address = Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
            return new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = true })
                { BaseAddress = new Uri(address) };
        }
        return factory.CreateClient(options);
    }
    public FakePasswordResetEmailSender EmailSender { get; }
    public FakeDeliveryEmailSender DeliveryMail => (FakeDeliveryEmailSender)Services.GetRequiredService<IDeliveryEmailSender>();
    public CapturedLogs Logs { get; }

    public static async Task<PasswordRecoveryTestHost> StartAsync(bool useKestrel = false, bool enableGoogle = false)
    {
        var host = new PasswordRecoveryTestHost(useKestrel, enableGoogle);
        try
        {
            await host.InitializeAsync();
            return host;
        }
        catch
        {
            await host.DisposeAsync();
            throw;
        }
    }

    private async Task InitializeAsync()
    {
        await using (var connection = new Microsoft.Data.SqlClient.SqlConnection(masterConnectionString))
        {
            await connection.OpenAsync();
            await using var create = connection.CreateCommand();
            create.CommandText = $"CREATE DATABASE [{databaseName}]";
            await create.ExecuteNonQueryAsync();
            databaseCreated = true;
        }

        Client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<StockMindDb>();
        await db.Database.EnsureCreatedAsync();
        await db.Database.ExecuteSqlRawAsync(DeliveryEvidenceGuards.ReceiptTrigger);
        await db.Database.ExecuteSqlRawAsync(DeliveryEvidenceGuards.AuditTrigger);
        await db.Database.ExecuteSqlRawAsync(DeliveryEvidenceGuards.OrderTrigger);
        var role = new Role { RoleName = "buyer" };
        var user = new User
        {
            Role = role,
            FullName = "Password Recovery Test",
            Email = Email,
            AccountStatus = "active",
            EmailVerified = true,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        user.PasswordHash = new PasswordHasher<User>().HashPassword(user, OldPassword);
        db.Users.Add(user);
        await db.SaveChangesAsync();
    }

    public async Task ResetAsync()
    {
        EmailSender.Clear();
        Logs.Clear();
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<StockMindDb>();
        db.PasswordResetTokens.RemoveRange(await db.PasswordResetTokens.ToListAsync());
        var user = await db.Users.SingleAsync(candidate => candidate.Email == Email);
        user.PasswordHash = new PasswordHasher<User>().HashPassword(user, OldPassword);
        user.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }

    public async ValueTask DisposeAsync()
    {
        Client?.Dispose();
        await factory.DisposeAsync();
        if (!databaseCreated) return;
        try
        {
            await using var connection = new Microsoft.Data.SqlClient.SqlConnection(masterConnectionString);
            await connection.OpenAsync();
            await using var drop = connection.CreateCommand();
            drop.CommandText = $"ALTER DATABASE [{databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{databaseName}];";
            await drop.ExecuteNonQueryAsync();
        }
        catch (Microsoft.Data.SqlClient.SqlException)
        {
            // The per-test database is disposable; a cleanup failure must not hide
            // the password recovery test result.
        }
    }

    private sealed class RecoveryWebApplicationFactory(
        string connectionString,
        FakePasswordResetEmailSender emailSender,
        CapturedLogs logs, bool enableGoogle) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            using var signingKey=System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
            var privateKey=Convert.ToBase64String(signingKey.ExportPkcs8PrivateKey());
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["SitePreview"] = "false",
                    ["Authentication:Google:ClientId"] = enableGoogle ? "verification-test-client" : null,
                    ["Authentication:Google:ClientSecret"] = enableGoogle ? "verification-test-secret" : null,
                    ["PasswordRecovery:PublicOrigin"] = "https://localhost",
                    ["Ollama:BaseUrl"] = "http://127.0.0.1:1/",
                    ["DeliverySignature:PrivateKey"]=privateKey,
                    ["DeliverySignature:KeyId"]="test",
                    ["DeliverySignature:OtpPepper"]=Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)),
                    ["DeliverySignature:PublicOrigin"]="https://localhost"
                }));
            builder.ConfigureLogging(logging => logging.AddProvider(logs));
            builder.ConfigureTestServices(services =>
            {
                // Test the post-provider completion flow with a signed external cookie,
                // without connecting to Google or registering a live OAuth provider.
                if (enableGoogle)
                    services.AddAuthentication().AddCookie("StockMind.Google.Pending", options => options.Cookie.Name = "StockMind.Google.Pending");
                services.RemoveAll<DbContextOptions<StockMindDb>>();
                services.RemoveAll<StockMindDb>();
                services.AddDbContext<StockMindDb>(options => options.UseSqlServer(connectionString,
                    sql => sql.MigrationsHistoryTable("__StockMindMvc2MigrationsHistory")));
                services.RemoveAll<IPasswordResetEmailSender>();
                services.AddSingleton<IPasswordResetEmailSender>(emailSender);
                services.RemoveAll<IDeliveryEmailSender>();
                services.AddSingleton<IDeliveryEmailSender,FakeDeliveryEmailSender>();
                foreach (var descriptor in services.Where(descriptor => descriptor.ServiceType == typeof(IHostedService)
                    && (descriptor.ImplementationType == typeof(RevenueMaintenanceHostedService) || descriptor.ImplementationType == typeof(DeliveryMaintenance))).ToArray())
                    services.Remove(descriptor);
            });
        }
    }
}

internal sealed record ResetEmail(string Recipient, string DisplayName, string ResetUrl);

internal sealed class FakePasswordResetEmailSender : IPasswordResetEmailSender
{
    private readonly ConcurrentQueue<ResetEmail> emails = new();
    private int connectionChecks;
    public IReadOnlyList<ResetEmail> Emails => emails.ToArray();
    public int ConnectionChecks => Volatile.Read(ref connectionChecks);

    public Task<string?> GetConfigurationIssueAsync(CancellationToken cancellationToken) => Task.FromResult<string?>(null);
    public Task<string?> CheckConnectionAsync(CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref connectionChecks);
        return Task.FromResult<string?>(null);
    }
    public Task SendAsync(string recipient, string displayName, string resetUrl, CancellationToken cancellationToken)
    {
        emails.Enqueue(new ResetEmail(recipient, displayName, resetUrl));
        return Task.CompletedTask;
    }
    public Task SendPasswordChangedAsync(string recipient, string displayName, CancellationToken cancellationToken) => Task.CompletedTask;
    public Task SendTestAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public void Clear()
    {
        while (emails.TryDequeue(out _)) { }
        Interlocked.Exchange(ref connectionChecks, 0);
    }
}

internal sealed class CapturedLogs : ILoggerProvider
{
    private readonly ConcurrentQueue<string> entries = new();
    public IReadOnlyList<string> Entries => entries.ToArray();
    public ILogger CreateLogger(string categoryName) => new CapturedLogger(entries);
    public void Clear()
    {
        while (entries.TryDequeue(out _)) { }
    }
    public void Dispose() { }

    private sealed class CapturedLogger(ConcurrentQueue<string> entries) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;
            var message = formatter(state, exception);
            if (exception is not null) message += " " + exception;
            entries.Enqueue(message);
        }
    }
}
