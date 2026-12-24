using System.ComponentModel.DataAnnotations;
using StockMind.Data;
using StockMind.Models;

namespace StockMind.Services;

public class PurchaseQuoteInput
{
    [Range(1, 100000)] public int Quantity { get; set; } = 1;
    [Range(0.01, 100000)] public decimal UnitCost { get; set; }
    [Range(0.01, 100000)] public decimal SellingPrice { get; set; }
    public PurchasePlanningInput Planning { get; set; } = new();
}

public sealed record PurchaseQuoteTotals(PurchaseEconomics Economics, decimal SupplierSubtotal,
    decimal Customs, decimal Taxes, decimal Packaging, decimal DiscountPercent, decimal Revenue,
    decimal TotalReturnReserve, decimal FullProfit, decimal? BreakEven, IReadOnlyList<PurchaseSellThrough> SellThrough)
{
    public decimal? QuotedUnitCost { get; init; }
    public decimal? QuotedSellingPrice { get; init; }
}

public static class PurchaseQuoteCalculator
{
    public const int EngineVersion = 2;
    public const decimal BudgetLimit = .25m;

    public static PurchaseQuoteTotals Calculate(PurchaseQuoteInput quote, int? quantity = null)
    {
        var units = quantity ?? quote.Quantity;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(units);
        var p = quote.Planning;
        var discount = p.QuantityDiscountPercent.GetValueOrDefault();
        var supplier = quote.UnitCost * (100 - discount) / 100 * units;
        var inbound = p.InboundTotal.GetValueOrDefault();
        var customs = p.CustomsTotal.GetValueOrDefault();
        var taxes = p.TaxesTotal.GetValueOrDefault();
        var packaging = p.PackagingTotal.GetValueOrDefault();
        var upfront = supplier + inbound + customs + taxes + packaging;
        var online = p.Channel == PurchaseChannel.StockMind;
        var feeRate = online ? CommissionAccountingService.MarketplaceRate : 0;
        var fee = quote.SellingPrice * feeRate;
        var reserve = quote.SellingPrice * p.ReturnRatePercent.GetValueOrDefault() / 100;
        var delivery = online ? p.DeliveryPerUnit.GetValueOrDefault() : 0;
        var proceeds = quote.SellingPrice - fee - reserve - delivery;
        var profit = proceeds * units - upfront;
        var revenue = quote.SellingPrice * units;
        decimal? share = p.BuyingBudget is > 0 ? upfront / p.BuyingBudget.Value * 100 : null;
        var economics = new PurchaseEconomics(upfront / units, inbound, inbound / units, upfront, feeRate * 100,
            fee, reserve, delivery, proceeds, profit / units, revenue > 0 ? profit / revenue * 100 : 0, share);
        var scenarios = new[] { 25, 50, 75, 100 }.Select(percent =>
        {
            var sold = (int)Math.Ceiling(units * percent / 100m);
            return new PurchaseSellThrough(percent, sold, units - sold, sold * proceeds - upfront);
        }).ToArray();
        return new(economics, supplier, customs, taxes, packaging, discount, revenue, reserve * units, profit,
            proceeds > 0 ? Math.Ceiling(upfront / proceeds) : null, scenarios)
        { QuotedUnitCost = quote.UnitCost, QuotedSellingPrice = quote.SellingPrice };
    }

    public static bool CanPreview(PurchaseQuoteInput quote) =>
        quote.Quantity is >= 1 and <= 100000 && quote.UnitCost is >= .01m and <= 100000
        && quote.SellingPrice is >= .01m and <= 100000
        && quote.Planning is { Channel: PurchaseChannel.InStore or PurchaseChannel.StockMind,
            InboundTotal: >= 0 and <= 100000, ReturnRatePercent: >= 0 and <= 100 }
        && (quote.Planning.Channel != PurchaseChannel.StockMind || quote.Planning.DeliveryPerUnit is >= 0 and <= 100000);

    public static int AffordableUnits(PurchaseQuoteInput quote)
    {
        if (quote.Planning.BuyingBudget is not decimal budget) return quote.Quantity;
        if (Calculate(quote, 1).Economics.UpfrontOrderCost > budget * BudgetLimit) return 0;
        var low = 1;
        var high = quote.Quantity;
        while (low < high)
        {
            var candidate = low + (high - low + 1) / 2;
            if (Calculate(quote, candidate).Economics.UpfrontOrderCost <= budget * BudgetLimit) low = candidate;
            else high = candidate - 1;
        }
        return low;
    }
}
