using System.Net;
using System.Net.Mail;
using System.Net.Sockets;
using MailKit.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using MimeKit;
using StockMind.Data;
using MailKitSmtpClient = MailKit.Net.Smtp.SmtpClient;

namespace StockMind.Services;

public interface IPasswordResetEmailSender
{
    Task<string?> GetConfigurationIssueAsync(CancellationToken cancellationToken);
    Task<string?> CheckConnectionAsync(CancellationToken cancellationToken);
    Task SendAsync(string recipient, string displayName, string resetUrl, CancellationToken cancellationToken);
    Task SendPasswordChangedAsync(string recipient, string displayName, CancellationToken cancellationToken);
    Task SendTestAsync(CancellationToken cancellationToken);
}

public interface IDeliveryEmailSender
{
    Task SendDeliveryAsync(string recipient, string subject, string body, CancellationToken cancellationToken);
}

public interface IPayoutReceiptEmailSender
{
    Task SendReceiptAsync(string recipient, string body, string filename, byte[] pdf, CancellationToken ct);
}

public sealed class SmtpPasswordResetEmailSender(
    IConfiguration configuration,
    StockMindDb db,
    IDataProtectionProvider dataProtection) : IPasswordResetEmailSender, IDeliveryEmailSender, IPayoutReceiptEmailSender, IDisposable
{
    // A prepared SMTP connection belongs to one request only.
    private MailKitSmtpClient? preparedClient;
    public void Dispose() => preparedClient?.Dispose();

    private readonly IDataProtector secretProtector = dataProtection.CreateProtector("StockMind.Admin.EmailDelivery.SmtpPassword.v1");
    private Task<(DeliverySettings? Settings, string? Issue)>? settingsTask;

    public async Task SendReceiptAsync(string recipient, string body, string filename, byte[] pdf, CancellationToken ct)
    {
        var settings = (await GetSettingsAsync(ct)).Settings ?? throw new InvalidOperationException("Email delivery is not configured.");
        using var message = new MailMessage(settings.From, new MailAddress(recipient)) {
            Subject = "StockMind payout received · إيصال استلام مستحقاتك", Body = body,
            BodyEncoding = System.Text.Encoding.UTF8, SubjectEncoding = System.Text.Encoding.UTF8
        };
        message.Attachments.Add(new Attachment(new MemoryStream(pdf, writable: false), filename, "application/pdf"));
        await DeliverAsync(message, settings, ct);
    }

    public async Task SendDeliveryAsync(string recipient, string subject, string body, CancellationToken cancellationToken)
    {
        var loaded = await GetSettingsAsync(cancellationToken);
        var settings = loaded.Settings ?? throw new InvalidOperationException("Email delivery is not configured.");
        using var message = new MailMessage(settings.From, new MailAddress(recipient)) { Subject = subject, Body = body };
        await DeliverAsync(message, settings, cancellationToken);
    }

    public async Task<string?> GetConfigurationIssueAsync(CancellationToken cancellationToken) =>
        (await GetSettingsAsync(cancellationToken)).Issue;

    public async Task SendAsync(string recipient, string displayName, string resetUrl, CancellationToken cancellationToken)
    {
        var loaded = await GetSettingsAsync(cancellationToken);
        var settings = loaded.Settings ?? throw new InvalidOperationException(loaded.Issue);
        const string expiry = "This link expires in 30 minutes and can be used once.";
        const string safety = "If you didn’t request this change, you can ignore this email.";
        using var message = new MailMessage(settings.From, new MailAddress(recipient))
        {
            Subject = "Reset your Stock Mind password | إعادة تعيين كلمة المرور",
            Body = $"Hello {displayName},\n\nReset your Stock Mind password using the link below.\n{resetUrl}\n\n{expiry} {safety}\n\nاستخدم الرابط أعلاه لتعيين كلمة مرور جديدة. الرابط صالح لمرة واحدة لمدة 30 دقيقة."
        };
        var url = WebUtility.HtmlEncode(resetUrl);
        var html = $"""
            <div style="max-width:520px;margin:auto;padding:28px;font:16px/1.6 Arial,sans-serif;color:#071735">
              <b style="font-size:22px">Stock<span style="color:#7030d4">Mind</span></b>
              <h2>Reset your password</h2>
              <p>Hello {WebUtility.HtmlEncode(displayName)},</p>
              <p>{expiry} {safety}</p>
              <p lang="ar" dir="rtl">لتعيين كلمة مرور جديدة، اضغط على الزر أدناه. الرابط صالح لمرة واحدة لمدة 30 دقيقة. إذا لم تطلب التغيير، يمكنك تجاهل الرسالة.</p>
              <a href="{url}" style="display:inline-block;background:#6526c8;color:white;text-decoration:none;padding:14px 20px;border-radius:12px;font-weight:bold">Set a new password · تعيين كلمة مرور جديدة</a>
              <p style="font-size:13px;word-break:break-all"><a href="{url}">{url}</a></p>
            </div>
            """;
        message.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(html, System.Text.Encoding.UTF8, "text/html"));
        await DeliverAsync(message, settings, cancellationToken);
    }

    public async Task SendPasswordChangedAsync(string recipient, string displayName, CancellationToken cancellationToken)
    {
        var (settings, issue) = await GetSettingsAsync(cancellationToken);
        if (settings is null) throw new InvalidOperationException(issue);
        using var message = new MailMessage(settings.From, new MailAddress(recipient))
        {
            Subject = "Your Stock Mind password was changed",
            Body = $"Hello {displayName},\n\nYour Stock Mind password was changed successfully. If you did not make this change, contact support immediately.\n\nتم تغيير كلمة مرور حسابك في Stock Mind. إذا لم تقم بهذا التغيير، تواصل مع الدعم فورًا."
        };
        await DeliverAsync(message, settings, cancellationToken);
    }

    public async Task SendTestAsync(CancellationToken cancellationToken)
    {
        var settings = (await GetSettingsAsync(cancellationToken)).Settings
            ?? throw new InvalidOperationException("Password reset email has not been configured.");
        using var message = new MailMessage(settings.From, settings.From)
        {
            Subject = "Stock Mind email delivery test",
            Body = "This test message was sent using the mail settings for Stock Mind password recovery."
        };
        await DeliverAsync(message, settings, cancellationToken);
    }

    public async Task<string?> CheckConnectionAsync(CancellationToken cancellationToken)
    {
        var (settings, issue) = await GetSettingsAsync(cancellationToken);
        if (settings is null) return issue;
        try
        {
            await DeliverAsync(null, settings, cancellationToken);
            return null;
        }
        catch (SmtpException ex) { return DeliveryError(ex); }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return "The SMTP server did not respond in time. Check the host, port, and network connection.";
        }
    }

    internal static string DeliveryError(SmtpException error) => error.InnerException switch
    {
        SslHandshakeException => "Stock Mind could not establish an encrypted connection to the mail server. Check TLS and the network on the computer running Stock Mind.",
        AuthenticationException or MailKit.Net.Smtp.SmtpCommandException { StatusCode: MailKit.Net.Smtp.SmtpStatusCode.AuthenticationRequired }
            => "The mail server rejected the SMTP sign-in. Check the username and app password.",
        SocketException => "Could not connect to the mail server. Check the SMTP host, port and network.",
        MailKit.Net.Smtp.SmtpCommandException ex => $"The mail server rejected the message (SMTP {(int)ex.StatusCode}). Check the sender address and sending limits.",
        MailKit.Net.Smtp.SmtpProtocolException => "The mail server closed the SMTP connection. Check the port and TLS settings.",
        _ => "The mail server could not accept the test message. Check the SMTP host, port, TLS, and sender address."
    };

    private async Task DeliverAsync(MailMessage? message, DeliverySettings settings, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(25));
        try
        {
            var client = preparedClient ??= await ConnectWithFallbackAsync(settings, timeout.Token);
            if (!client.IsAuthenticated && settings.Credentials is { } credentials)
            {
                if (IsGmailHost(settings.Host) && client.IsSecure && client.AuthenticationMechanisms.Contains("LOGIN"))
                    await client.AuthenticateAsync(new SaslMechanismLogin(credentials), timeout.Token);
                else
                    await client.AuthenticateAsync(credentials, timeout.Token);
            }
            if (message is not null)
            {
                using var mime = MimeMessage.CreateFromMailMessage(message);
                await client.SendAsync(FormatOptions.Default, new MailKit.SendRequest(mime), timeout.Token);
            }
        }
        catch (Exception ex) when (ex is AuthenticationException or SslHandshakeException
            or MailKit.Net.Smtp.SmtpCommandException or MailKit.Net.Smtp.SmtpProtocolException
            or SocketException or IOException or NotSupportedException)
        {
            throw new SmtpException("SMTP delivery failed.", ex);
        }
        catch (TimeoutException ex)
        {
            throw new OperationCanceledException("SMTP delivery timed out.", ex);
        }
    }

    private static async Task<MailKitSmtpClient> ConnectWithFallbackAsync(DeliverySettings settings, CancellationToken cancellationToken)
    {
        var security = settings.Port == 465 ? SecureSocketOptions.SslOnConnect
            : settings.EnableSsl ? SecureSocketOptions.StartTls : SecureSocketOptions.None;
        if (!IsGmailHost(settings.Host))
            return await ConnectAsync(settings.Host, settings.Port, security, cancellationToken);

        using var firstAttempt = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        firstAttempt.CancelAfter(TimeSpan.FromSeconds(7));
        try
        {
            return await ConnectAsync(settings.Host, settings.Port, security, firstAttempt.Token);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested
            && (ex is TimeoutException or SocketException || ex is OperationCanceledException && firstAttempt.IsCancellationRequested))
        {
            // Retry only before authentication or message submission.
            return settings.Port == 587
                ? await ConnectAsync(settings.Host, 465, SecureSocketOptions.SslOnConnect, cancellationToken)
                : await ConnectAsync(settings.Host, 587, SecureSocketOptions.StartTls, cancellationToken);
        }
    }

    private static async Task<MailKitSmtpClient> ConnectAsync(string host, int port, SecureSocketOptions security,
        CancellationToken cancellationToken)
    {
        var client = new MailKitSmtpClient();
        try
        {
            await client.ConnectAsync(host, port, security, cancellationToken);
            return client;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    private Task<(DeliverySettings? Settings, string? Issue)> GetSettingsAsync(CancellationToken cancellationToken) =>
        settingsTask ??= LoadSettingsAsync(cancellationToken);

    internal static bool IsGmailHost(string? host) =>
        string.Equals(host?.Trim(), "smtp.gmail.com", StringComparison.OrdinalIgnoreCase);

    internal static bool IsGmailAddress(string? value) =>
        MailAddress.TryCreate(value, out var address)
        && (address.Host.Equals("gmail.com", StringComparison.OrdinalIgnoreCase)
            || address.Host.Equals("googlemail.com", StringComparison.OrdinalIgnoreCase));

    internal static string? ResolveHost(string? host, string? from, string? username)
    {
        var value = host?.Trim();
        if (value is not null && Uri.TryCreate("smtp://" + value, UriKind.Absolute, out var pasted)
            && IsGmailHost(pasted.Host) && pasted.UserInfo.Length == 0 && pasted.AbsolutePath is "" or "/"
            && pasted.Query.Length == 0 && pasted.Fragment.Length == 0)
            return "smtp.gmail.com";

        if (string.Equals(value, "gmail.com", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "googlemail.com", StringComparison.OrdinalIgnoreCase))
            return "smtp.gmail.com";

        if (!string.IsNullOrWhiteSpace(value) && Uri.CheckHostName(value) != UriHostNameType.Unknown)
            return value;

        return IsGmailAddress(from) || IsGmailAddress(username) ? "smtp.gmail.com" : null;
    }

    private async Task<(DeliverySettings? Settings, string? Issue)> LoadSettingsAsync(CancellationToken cancellationToken)
    {
        var keys = new[]
        {
            "email.smtp.host", "email.smtp.port", "email.smtp.from", "email.smtp.username",
            "email.smtp.password.protected", "email.smtp.ssl"
        };
        var hasCompleteDeploymentSettings = new[]
        {
            configuration["Smtp:Host"], configuration["Smtp:Port"], configuration["Smtp:From"],
            configuration["Smtp:Username"], configuration["Smtp:Password"], configuration["Smtp:EnableSsl"]
        }.All(value => !string.IsNullOrWhiteSpace(value));
        var values = hasCompleteDeploymentSettings
            ? new Dictionary<string, string?>()
            : await db.SiteSettings.AsNoTracking().Where(setting => keys.Contains(setting.SettingKey))
                .ToDictionaryAsync(setting => setting.SettingKey, setting => setting.SettingValue, cancellationToken);

        // Environment variables and User Secrets are deployment-owned settings.
        // Prefer them so password recovery does not depend on an administrator
        // editing the site settings page; retain saved settings for existing installs.
        string? Value(string databaseKey, string configurationKey) =>
            !string.IsNullOrWhiteSpace(configuration[configurationKey])
                ? configuration[configurationKey]
                : values.TryGetValue(databaseKey, out var stored) && !string.IsNullOrWhiteSpace(stored)
                    ? stored
                    : null;

        var rawHost = Value("email.smtp.host", "Smtp:Host");
        var from = Value("email.smtp.from", "Smtp:From");
        var username = Value("email.smtp.username", "Smtp:Username");
        var host = ResolveHost(rawHost, from, username);
        if (host is null)
            return (null, string.IsNullOrWhiteSpace(rawHost) ? "No SMTP server has been saved." : "The saved SMTP server hostname is invalid.");
        var isGmail = IsGmailHost(host);
        if (isGmail && !MailAddress.TryCreate(from, out _) && IsGmailAddress(username))
            from = username;
        if (!MailAddress.TryCreate(from, out var fromAddress))
            return (null, "Enter a valid sender email address.");

        var portValue = Value("email.smtp.port", "Smtp:Port");
        var port = 587;
        if (!string.IsNullOrWhiteSpace(portValue)
            && (!int.TryParse(portValue, out port) || port is < 1 or > 65535))
            return (null, "Enter a valid SMTP port.");
        var enableSsl = !bool.TryParse(Value("email.smtp.ssl", "Smtp:EnableSsl"), out var ssl) || ssl;
        if (isGmail)
        {
            if (port is not (465 or 587)) return (null, "Use port 587 or 465 for Gmail.");
            enableSsl = true;
            if (string.IsNullOrWhiteSpace(username)) username = fromAddress.Address;
        }
        else if (port == 465)
            return (null, "Port 465 uses implicit TLS. Set the provider's STARTTLS port, usually 587.");

        if (string.IsNullOrWhiteSpace(username))
            return (new(host.Trim(), port, fromAddress, enableSsl, null), null);

        var password = configuration["Smtp:Password"];
        if (string.IsNullOrWhiteSpace(password)
            && values.TryGetValue("email.smtp.password.protected", out var protectedPassword)
            && !string.IsNullOrWhiteSpace(protectedPassword))
        {
            try
            {
                password = secretProtector.Unprotect(protectedPassword);
            }
            catch (System.Security.Cryptography.CryptographicException) when (!string.IsNullOrWhiteSpace(password))
            {
                // The deployment's configured secret can still be used if the saved key was lost.
            }
            catch (System.Security.Cryptography.CryptographicException)
            {
                return (null, "Enter the SMTP password again. The saved credential cannot be opened by this deployment.");
            }
        }

        if (isGmail && password is not null)
            password = string.Concat(password.Where(c => !char.IsWhiteSpace(c)));
        if (string.IsNullOrWhiteSpace(password))
            return (null, isGmail ? "Enter the Google app password for the SMTP account." : "Enter the SMTP password for the sending account.");
        if (isGmail && IsExampleGmailPassword(password))
            return (null, "Replace the example Gmail SMTP password with the real Google App Password in User Secrets or the deployment secret store.");
        return (new(host.Trim(), port, fromAddress, enableSsl, new NetworkCredential(username.Trim(), password)), null);
    }

    private static bool IsExampleGmailPassword(string password) =>
        new[] { "google app password", "app password here", "replace", "placeholder", "your-password", "هنا", "كلمة المرور" }
            .Any(marker => password.Contains(marker, StringComparison.OrdinalIgnoreCase));

    private sealed record DeliverySettings(string Host, int Port, MailAddress From, bool EnableSsl, NetworkCredential? Credentials);
}
