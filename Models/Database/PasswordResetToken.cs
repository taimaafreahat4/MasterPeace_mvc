namespace StockMind.Models.Database;

/// <summary>
/// A single-use password reset token. Only the SHA-256 digest is persisted;
/// the raw token exists only in the reset URL sent to the user.
/// </summary>
public sealed class PasswordResetToken
{
    public long PasswordResetTokenId { get; set; }
    public long UserId { get; set; }
    public string TokenHash { get; set; } = "";
    public DateTime ExpiresAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UsedAt { get; set; }

    public User User { get; set; } = null!;
}
