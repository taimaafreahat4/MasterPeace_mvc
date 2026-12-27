using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace StockMind.Models;

public sealed class GoogleAccountForm
{
    [Required, RegularExpression("buyer|seller")]
    public string? Role { get; set; }

    [StringLength(90, MinimumLength = 2)] public string? FullName { get; set; }
    [Phone, StringLength(22)] public string? Phone { get; set; }
    [StringLength(100, MinimumLength = 2)] public string? Country { get; set; } = "Jordan";
    [StringLength(100, MinimumLength = 2)] public string? City { get; set; }
    [StringLength(200, MinimumLength = 6)] public string? StreetAddress { get; set; }
    [ValidateNever] public SellerVerificationForm Verification { get; set; } = new();
}
