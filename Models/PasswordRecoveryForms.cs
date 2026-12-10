using System.ComponentModel.DataAnnotations;

namespace StockMind.Models;

public sealed class ForgotPasswordForm
{
    [Required, EmailAddress, StringLength(255)] public string Email { get; set; } = "";
}

public sealed class ResetPasswordForm
{
    [Required, EmailAddress, StringLength(255)] public string Email { get; set; } = "";
    [Required, StringLength(2048)] public string Token { get; set; } = "";
    [Required, DataType(DataType.Password), StringLength(128, MinimumLength = 12)] public string Password { get; set; } = "";
    [Required, DataType(DataType.Password), StringLength(128), Compare(nameof(Password))] public string ConfirmPassword { get; set; } = "";
}
