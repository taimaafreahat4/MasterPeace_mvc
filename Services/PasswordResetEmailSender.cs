using System.Net;
using System.Net.Mail;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using StockMind.Data;

namespace StockMind.Services;

public interface IPasswordResetEmailSender
{
    Task SendAsync(string recipient, string displayName, string resetUrl, CancellationToken cancellationToken);
}

public sealed class SmtpPasswordResetEmailSender(
    IConfiguration configuration,
    StockMindDb db,
    IDataProtectionProvider dataProtection) : IPasswordResetEmailSender
{
    private readonly IDataProtector secretProtector = dataProtection.CreateProtector("StockMind.Admin.EmailDelivery.SmtpPassword.v1");

    public async Task SendAsync(string recipient, string displayName, string resetUrl, CancellationToken cancellationToken)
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

        var host = Value("email.smtp.host", "Smtp:Host");
        var from = Value("email.smtp.from", "Smtp:From");
        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(from))
            throw new InvalidOperationException("Password reset email has not been configured by the site administrator.");

        var portValue = Value("email.smtp.port", "Smtp:Port");
        var port = int.TryParse(portValue, out var parsedPort) && parsedPort is > 0 and <= 65535 ? parsedPort : 587;
        using var message = new MailMessage(from, recipient)
        {
            Subject = "Reset your Stock Mind password",
            IsBodyHtml = true,
            Body = $"<p>Hello {WebUtility.HtmlEncode(displayName)},</p><p>We received a request to reset your Stock Mind password.</p><p><a href=\"{WebUtility.HtmlEncode(resetUrl)}\">Set a new password</a></p><p>This secure link expires in 30 minutes and can only be used once. If you did not request this, you can ignore this email.</p><p>Stock Mind</p>"
        };
        message.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(
            $"Hello {displayName},\n\nReset your Stock Mind password using this link (expires in 30 minutes):\n{resetUrl}\n\nIf you did not request this, ignore this email.", null, "text/plain"));

        using var client = new SmtpClient(host, port)
        {
            EnableSsl = bool.TryParse(Value("email.smtp.ssl", "Smtp:EnableSsl"), out var ssl) ? ssl : true,
            DeliveryMethod = SmtpDeliveryMethod.Network
        };
        var username = Value("email.smtp.username", "Smtp:Username");
        var password = values.TryGetValue("email.smtp.password.protected", out var protectedPassword)
            && !string.IsNullOrWhiteSpace(protectedPassword)
                ? secretProtector.Unprotect(protectedPassword)
                : configuration["Smtp:Password"];
        if (!string.IsNullOrWhiteSpace(username)) client.Credentials = new NetworkCredential(username, password);
        await client.SendMailAsync(message, cancellationToken);
    }
}
