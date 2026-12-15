namespace StockMind.Models.Database;

public sealed class CustomerAIProductResult
{
    public long ResultId { get; set; }
    public long MessageId { get; set; }
    public long ProductId { get; set; }
    public decimal RankingScore { get; set; }
    public string? MatchReasons { get; set; }
    public CustomerAIMessage Message { get; set; } = null!;
    public Product Product { get; set; } = null!;
}
