namespace StockMind.Models.Database;

public sealed class GoogleAccountLink
{
    public string Subject { get; set; } = "";
    public long UserId { get; set; }
    public User User { get; set; } = null!;
}
