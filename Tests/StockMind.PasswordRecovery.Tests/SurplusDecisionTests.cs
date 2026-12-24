using StockMind.Services;
using Xunit;

namespace StockMind.PasswordRecovery.Tests;

public sealed class SurplusDecisionTests
{
    [Theory]
    [InlineData(10, 21, "High", false)]
    [InlineData(21, 21, "Low", true)]
    [InlineData(100, 21, "Moderate", false)]
    [InlineData(100, 0, "Insufficient data", true)]
    [InlineData(0, 21, "High", true)]
    public void StockDecisionOverridesContradictoryModelOutput(int stock, int sales, string risk, bool arabic)
    {
        var request = new SurplusAiRequest("Product", stock, 16m, sales, 30, 10, "New", true, 999, 999, 999);
        var hallucinated = new SurplusAiResult("Clear all stock", "Stock 10 is within range 16 to 26", "Low", 99, "Reduce prices");
        var result = LocalSellerAiService.GroundSurplusResult(request, hallucinated, arabic);
        Assert.Equal(risk, result.Risk);
        Assert.Null(result.Confidence);
        Assert.DoesNotContain("within range", result.Reasoning);
        if (risk != "Moderate") Assert.Null(result.PricingGuidance);
        if (risk == "High") Assert.Contains(arabic ? "قطعة إضافية" : "additional units", result.Reasoning);
    }
}
