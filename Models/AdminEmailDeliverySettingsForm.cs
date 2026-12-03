using System.ComponentModel.DataAnnotations;

namespace StockMind.Models;

public sealed class AdminEmailDeliverySettingsForm
{
    [Required, StringLength(255)]
    public string Host { get; set; } = "";

    [Range(1, 65535)]
    public int Port { get; set; } = 587;

    [Required, EmailAddress, StringLength(255)]
    public string FromEmail { get; set; } = "";

    [StringLength(255)]
    public string Username { get; set; } = "";

    [DataType(DataType.Password), StringLength(1000)]
    public string Password { get; set; } = "";

    public bool EnableSsl { get; set; } = true;

    public bool PasswordConfigured { get; set; }
}
