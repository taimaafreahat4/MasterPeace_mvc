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
    Task SendAsync(string recipient, string displayName, string resetUrl, CancellationToken cancellationToken);
    Task SendTestAsync(CancellationToken cancellationToken);
}

public sealed class SmtpPasswordResetEmailSender(
    IConfiguration configuration,
    StockMindDb db,
    IDataProtectionProvider dataProtection) : IPasswordResetEmailSender
{
    private readonly IDataProtector secretProtector = dataProtection.CreateProtector("StockMind.Admin.EmailDelivery.SmtpPassword.v1");
    private Task<(DeliverySettings? Settings, string? Issue)>? settingsTask;

    public async Task<string?> GetConfigurationIssueAsync(CancellationToken cancellationToken) =>
        (await GetSettingsAsync(cancellationToken)).Issue;

    public async Task SendAsync(string recipient, string displayName, string resetUrl, CancellationToken cancellationToken)
    {
        var settings = (await GetSettingsAsync(cancellationToken)).Settings
            ?? throw new InvalidOperationException("Password reset email has not been configured.");
        using var message = new MailMessage(settings.From, new MailAddress(recipient))
        {
            Subject = "Reset your Stock Mind password",
            Body = $"Hello {displayName},\n\nUse this link to set a new password for Stock Mind:\n{resetUrl}\n\nThe link expires in 30 minutes and can be used once. If you did not request it, ignore this email."
        };
        message.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(
            $"<p>Hello {WebUtility.HtmlEncode(displayName)},</p><p>Use the link below to set a new password for Stock Mind.</p><p><a href=\"{WebUtility.HtmlEncode(resetUrl)}\">Set a new password</a></p><p>The link expires in 30 minutes and can be used once. If you did not request it, ignore this email.</p>",
            System.Text.Encoding.UTF8, "text/html"));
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

    private static async Task DeliverAsync(MailMessage message, DeliverySettings settings, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(25));
        try
        {
            using var client = await ConnectWithFallbackAsync(settings, timeout.Token);
            if (settings.Credentials is { } credentials)
                await client.AuthenticateAsync(credentials, timeout.Token);
            var request = new MailKit.SendRequest(MimeMessage.CreateFromMailMessage(message));
            await client.SendAsync(FormatOptions.Default, request, timeout.Token);
        }
        catch (Exception ex) when (ex is AuthenticationException or SslHandshakeException
            or MailKit.Net.Smtp.SmtpCommandException or SocketException or IOException or NotSupportedException)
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
        if (!IsGmailHost(settings.Host) || settings.Port != 587)
            return await ConnectAsync(settings.Host, settings.Port, security, cancellationToken);

        using var firstAttempt = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        firstAttempt.CancelAfter(TimeSpan.FromSeconds(7));
        try
        {
            return await ConnectAsync(settings.Host, settings.Port, security, firstAttempt.Token);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested
            && (ex is TimeoutException || ex is OperationCanceledException && firstAttempt.IsCancellationRequested))
        {
            // Retry only before authentication or message submission.
            return await ConnectAsync(settings.Host, 465, SecureSocketOptions.SslOnConnect, cancellationToken);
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
        var values = await db.SiteSettings.AsNoTracking().Where(setting => keys.Contains(setting.SettingKey))
            .ToDictionaryAsync(setting => setting.SettingKey, setting => setting.SettingValue, cancellationToken);

        string? Value(string databaseKey, string configurationKey) =>
            values.TryGetValue(databaseKey, out var stored) && !string.IsNullOrWhiteSpace(stored)
                ? stored
                : configuration[configurationKey];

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
        if (values.TryGetValue("email.smtp.password.protected", out var protectedPassword)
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
        return (new(host.Trim(), port, fromAddress, enableSsl, new NetworkCredential(username.Trim(), password)), null);
    }

    private sealed record DeliverySettings(string Host, int Port, MailAddress From, bool EnableSsl, NetworkCredential? Credentials);
}
