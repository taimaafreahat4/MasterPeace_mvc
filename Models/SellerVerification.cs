using System.ComponentModel.DataAnnotations;
using StockMind.Models.Database;

namespace StockMind.Models;

public sealed class SellerVerificationRequest
{
    public long Id { get; set; }
    public long SellerId { get; set; }
    public SellerProfile Seller { get; set; } = null!;
    public string LegalBusinessName { get; set; } = "";
    public string RegistrationNumber { get; set; } = "";
    public string BusinessAddress { get; set; } = "";
    public string ApplicantCapacity { get; set; } = "owner";
    public bool RequiresActivityLicense { get; set; }
    public string Status { get; set; } = "submitted";
    public DateTime SubmittedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReviewedAt { get; set; }
    public long? ReviewedByUserId { get; set; }
    public string? ReviewNotes { get; set; }
    public bool RegistryChecked { get; set; }
    public bool IdentityChecked { get; set; }
    public bool AuthorityChecked { get; set; }
    public bool LicenseChecked { get; set; }
    public ICollection<SellerVerificationDocument> Documents { get; set; } = new List<SellerVerificationDocument>();
}

public sealed class SellerVerificationDocument
{
    public long Id { get; set; }
    public long RequestId { get; set; }
    public SellerVerificationRequest Request { get; set; } = null!;
    public string Kind { get; set; } = "";
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public byte[] Content { get; set; } = [];
    public int Length { get; set; }
}

public sealed class SellerVerificationForm
{
    [Required, StringLength(180, MinimumLength = 2), Display(Name = "Legal business name")]
    public string LegalBusinessName { get; set; } = "";
    [Required, StringLength(80, MinimumLength = 2), Display(Name = "Business registration number")]
    public string RegistrationNumber { get; set; } = "";
    [Required, StringLength(400, MinimumLength = 6), Display(Name = "Business address")]
    public string BusinessAddress { get; set; } = "";
    [Required, RegularExpression("^(owner|representative)$")]
    public string ApplicantCapacity { get; set; } = "owner";
    public bool RequiresActivityLicense { get; set; }
    public bool Declaration { get; set; }
    public IFormFile? Registration { get; set; }
    public IFormFile? Identity { get; set; }
    public IFormFile? Authorization { get; set; }
    public IFormFile? ActivityLicense { get; set; }
    public IFormFile? GoodsInvoice { get; set; }
}

public sealed class SellerVerificationReviewForm
{
    public long Id { get; set; }
    [Required, RegularExpression("^(approved|changes_requested|rejected)$")]
    public string Decision { get; set; } = "";
    [StringLength(1000)] public string? Notes { get; set; }
    public bool RegistryChecked { get; set; }
    public bool IdentityChecked { get; set; }
    public bool AuthorityChecked { get; set; }
    public bool LicenseChecked { get; set; }
}

public sealed record SellerVerificationPage(SellerProfile Seller, SellerVerificationRequest? Latest,
    SellerVerificationForm Form, IReadOnlyList<SellerVerificationRequest> History)
{
    public bool CanSubmit => Seller.VerificationStatus != "approved" && Latest?.Status != "submitted";
}

public static class SellerVerificationLabels
{
    public static string Status(string status) => status switch
    {
        "submitted" => "Under review", "changes_requested" => "Changes requested",
        "approved" => "Approved", "rejected" => "Not approved", _ => "Documents needed"
    };
    public static string Document(string kind) => kind switch
    {
        "registration" => "Business registration", "identity" => "Owner / representative ID",
        "authorization" => "Authorization letter", "license" => "Activity license",
        "invoice" => "Goods invoice", _ => "Document"
    };
}
