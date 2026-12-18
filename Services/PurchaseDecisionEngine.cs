using System.Globalization;
using StockMind.Data;
using StockMind.Models;

namespace StockMind.Services;

public static class PurchaseDecisionEngine
{
    public const int MinimumOrders = 30;
    public const decimal MinimumMargin = 10;
    private const int TargetSellingDays = 60;
    private const int SlowSellingDays = 90;
    private const int SufficientStockDays = 45;
    internal const decimal MaximumCapitalShare = .25m;

    public static FirstPurchaseAssessment Evaluate(PurchaseForm quote, DateOnly today, string location,
        PurchaseSubstitute? substitute, PurchaseMapPoint? point, string? address, PurchaseEvidenceSnapshot evidence)
    {
        var inputs = quote.Planning;
        var online = inputs.Channel == PurchaseChannel.StockMind;
        var inboundShipment = Money(inputs.InboundTotal.GetValueOrDefault());
        var extraCosts = Money(inputs.CustomsTotal.GetValueOrDefault() + inputs.TaxesTotal.GetValueOrDefault() + inputs.PackagingTotal.GetValueOrDefault());
        var discount = (inputs.MinimumOrderQuantity is int minimum && quote.Quantity >= minimum) ? inputs.QuantityDiscountPercent.GetValueOrDefault() / 100 : 0;
        var discountedCost = Money(quote.UnitCost * (1 - discount));
        var inboundPerUnit = quote.Quantity > 0 ? inboundShipment / quote.Quantity : inboundShipment;
        var landed = Money(discountedCost + (quote.Quantity > 0 ? (inboundShipment + extraCosts) / quote.Quantity : 0));
        var upfrontOrderCost = Money(discountedCost * quote.Quantity + inboundShipment + extraCosts);
        var feeRate = online ? CommissionAccountingService.MarketplaceRate : 0;
        var fee = Money(quote.SellingPrice * feeRate);
        var returns = Money(quote.SellingPrice * inputs.ReturnRatePercent.GetValueOrDefault() / 100);
        var outbound = online ? Money(inputs.DeliveryPerUnit.GetValueOrDefault()) : 0;
        var proceeds = quote.SellingPrice - fee - returns - outbound;
        var margin = Money((proceeds - landed) / quote.SellingPrice * 100);
        decimal? share = inputs.BuyingBudget is > 0 ? upfrontOrderCost / inputs.BuyingBudget * 100 : null;
        var economics = new PurchaseEconomics(landed, inboundShipment, inboundPerUnit, upfrontOrderCost,
            feeRate * 100, fee, returns, outbound, proceeds,
            proceeds - landed, margin, share);

        var baseAssessment = FirstPurchaseAssessment.Evaluate(quote, today, location, substitute, point, address);
        var fit = baseAssessment.Fit!;
        var recordedStock = substitute?.FreeUnits;
        var stock = recordedStock ?? inputs.CurrentStockUnits.GetValueOrDefault();
        var confirmed = quote.ConfirmedCustomerUnits.GetValueOrDefault();
        var covered = quote.CustomerAcceptsSubstitute && confirmed > 0 ? Math.Min(stock, confirmed) : 0;
        var remainingConfirmed = Math.Max(0, confirmed - covered);
        var (pace, trend, source, orders, confidence) = Demand(quote, evidence, online);
        var uncommittedUnits = Math.Max(0, quote.Quantity - remainingConfirmed);
        var plannedDays = uncommittedUnits == 0 ? 0m : Days(uncommittedUnits, pace);
        var stockDays = Days(stock, pace);
        var priceReference = online ? evidence.Market.MedianPrice : inputs.LocalComparablePrice ?? evidence.Market.LocalMedianPrice;
        var priceSource = online ? "matching Stock Mind listings" : inputs.LocalComparablePrice.HasValue
            ? "your local price check" : "matching local Stock Mind listings";
        decimal? pricePremium = priceReference > 0 ? (quote.SellingPrice - priceReference) / priceReference * 100 : null;
        var lowerPriceSellers = online ? evidence.Market.SellersBelowQuote : evidence.Market.LocalSellersBelowQuote;
        var reliablePrice = online ? evidence.Market.Sellers >= 2 : inputs.LocalComparablePrice.HasValue || evidence.Market.LocalSellers >= 2;
        var heavyCompetition = pricePremium > 10 || lowerPriceSellers >= 5;
        var supplierRisk = inputs.SupplierRating < 3 || inputs.SupplierOnTimePercent < 80;
        var expiresAtArrival = inputs.ShelfDaysOnArrival == 0
            || (online && inputs.ShelfDaysOnArrival is int expiryDays && expiryDays <= inputs.DeliveryDays.GetValueOrDefault());
        var customerArrival = fit.ArrivesOn.AddDays(online ? inputs.DeliveryDays.GetValueOrDefault() : 0);
        var lateSeason = fit.Factors[2].Level == PurchaseFitLevel.Unfavorable || fit.Factors[3].Level == PurchaseFitLevel.Unfavorable
            || (fit.NeededBy is DateOnly needed && customerArrival > needed);
        var cannotConfirmLongLead = quote.NeededBy is null && quote.SupplierLeadTimeDays > 30 && remainingConfirmed > 0;
        var hasStockCoverage = pace is > 0 && stock >= pace.Value * SufficientStockDays
            && remainingConfirmed == 0 && (confirmed == 0 || quote.CustomerAcceptsSubstitute);

        var hasEnoughTiming = fit.TargetSeason.HasValue && !lateSeason && !cannotConfirmLongLead;
        var maxWindow = Math.Min(TargetSellingDays,
            fit.SeasonEnds is DateOnly end ? Math.Max(0, end.DayNumber - fit.ArrivesOn.DayNumber + 1) : TargetSellingDays);
        maxWindow = Math.Min(maxWindow, inputs.ShelfDaysOnArrival ?? TargetSellingDays);
        var stockAtArrival = stock;
        if (pace is > 0)
            stockAtArrival = Math.Max(0, stock - (int)Math.Min(stock, decimal.Floor(pace.Value * quote.SupplierLeadTimeDays)));
        var demandCap = pace is > 0
            ? Math.Max(0, decimal.Floor(pace.Value * maxWindow) - stockAtArrival)
            : remainingConfirmed;
        var expiresBeforeLikelySale = inputs.ShelfDaysOnArrival is int shelfLife && shelfLife < TargetSellingDays
            && pace is > 0 && decimal.Floor(pace.Value * shelfLife) <= stockAtArrival;
        var capitalCap = inputs.BuyingBudget is decimal budget
            ? decimal.Floor(budget * MaximumCapitalShare / (landed > 0 ? landed : 1)) : quote.Quantity;
        var views = online ? inputs.DailyProductViews : quote.VisitorsPerDay;
        var conversionPace = views is int visits && inputs.ConversionPercent is decimal conversion ? visits * conversion / 100 : (decimal?)null;
        var channelTraffic = conversionPace is decimal trafficPace
            ? $" {views:N0} daily visits × {Percent(inputs.ConversionPercent!.Value)} entered conversion gives {trafficPace:0.##} units/day as a planning cap."
            : !online && views is int traffic ? $" {traffic:N0} daily visitors from your entry." : "";
        if (conversionPace.HasValue)
            demandCap = Math.Min(demandCap, Math.Max(remainingConfirmed, decimal.Floor(conversionPace.Value * maxWindow) - stockAtArrival));
        // Explicit requests are a separate, self-reported demand floor; historical averages cannot erase them.
        demandCap = Math.Max(demandCap, remainingConfirmed);
        var limitedByEvidence = confidence == PurchaseConfidence.Low || !reliablePrice || heavyCompetition
            || evidence.Market.CheaperLot is not null || inputs.BuyingBudget is null || supplierRisk || trend is null or < 0 || !hasEnoughTiming
            || evidence.Equivalent is not { Orders90: >= MinimumOrders, Units30: > 0 };
        var candidate = (int)Math.Clamp(Math.Min(demandCap, capitalCap), 0, quote.Quantity);

        (FirstPurchaseOutcome Outcome, int? Units, string Reason) Decide()
        {
            if (margin < MinimumMargin)
                return (FirstPurchaseOutcome.AvoidOrder, 0, $"Estimated net margin is {Percent(margin)}. The purchase needs at least {MinimumMargin}% under the entered costs.");
            if (hasStockCoverage || (confirmed > 0 && covered >= confirmed))
                return (FirstPurchaseOutcome.UseExistingStock, 0, hasStockCoverage
                    ? $"{stock:N0} free units cover about {stockDays:N0} days at the observed pace. Review after stock falls below {SufficientStockDays} days."
                    : $"{covered:N0} units of the accepted alternative cover the {confirmed:N0} customer commitments.");
            if (lateSeason || cannotConfirmLongLead)
                return (FirstPurchaseOutcome.HoldTiming, 0, lateSeason
                    ? $"Arrival on {customerArrival:dd MMM yyyy} misses the selling window or customer deadline."
                    : $"The supplier needs {quote.SupplierLeadTimeDays} days. Confirm how long the customers who requested {confirmed:N0} units can wait.");
            if (expiresAtArrival || expiresBeforeLikelySale)
                return (FirstPurchaseOutcome.AvoidRisk, 0, $"With {inputs.ShelfDaysOnArrival} selling days before expiry, demand at the selected pace does not support ordering a unit.");
            if (capitalCap < 1)
                return (FirstPurchaseOutcome.HoldCapital, 0, $"Even one landed unit at {Currency(landed)} would exceed 25% of the entered {Currency(inputs.BuyingBudget!.Value)} buying budget.");
            if (candidate == 0)
                return (FirstPurchaseOutcome.ValidateDemand, null, "The available demand evidence supports waiting. Confirm more local demand before committing to stock.");
            if (candidate == quote.Quantity && remainingConfirmed >= quote.Quantity && inputs.BuyingBudget.HasValue
                && !supplierRisk && !heavyCompetition && evidence.Market.CheaperLot is null)
                return (FirstPurchaseOutcome.Proceed, candidate,
                    $"The customer requests you entered cover all {candidate:N0} planned units. The order fits the buying-budget limit and passes the entered cost and timing checks. Verify those requests before paying.");
            if (candidate == quote.Quantity && !limitedByEvidence && plannedDays <= TargetSellingDays)
                return (FirstPurchaseOutcome.Proceed, candidate, $"The proposed {candidate:N0} units are within the {TargetSellingDays}-day selling window and the {MaximumCapitalShare:P0} buying-budget limit.");

            var pilotCap = confidence == PurchaseConfidence.Low ? 10 : Math.Max(1, quote.Quantity / 2);
            var suggested = limitedByEvidence ? Math.Min(candidate, pilotCap) : candidate;
            if (suggested == 0)
                return (FirstPurchaseOutcome.ValidateDemand, null, $"The current evidence does not support the planned {quote.Quantity:N0}-unit order. Confirm demand and costs before buying.");
            var message = plannedDays > TargetSellingDays
                ? $"The planned {quote.Quantity:N0} units could take about {plannedDays:N0} days to sell. Start with {suggested:N0} units."
                : share > 25 ? $"The full order would use {Percent(share.Value)} of the buying budget. The smaller order stays within 25%."
                : $"Test with {suggested:N0} of the planned {quote.Quantity:N0} units while you verify the flagged demand, cost and supplier assumptions.";
            if (plannedDays > TargetSellingDays && share > 25)
                message += $" The full order also uses {Percent(share.Value)} of the entered budget, above the 25% allocation.";
            return (FirstPurchaseOutcome.Pilot, suggested, message);
        }

        var decision = Decide();
        string StockText() => $"{stock:N0} free units from {(recordedStock.HasValue ? "inventory records" : "your entry")}"
            + (stockDays is decimal days ? $" · about {days:N0} days of stock." : " · no reliable coverage estimate.");
        var reasons = new PurchaseFitFactor[]
        {
            new("Net margin", margin < MinimumMargin ? PurchaseFitLevel.Unfavorable : PurchaseFitLevel.Favorable,
                $"{Percent(margin)} · {Currency(economics.NetPerUnit)} per unit. Minimum {MinimumMargin}%."),
            new("Selling speed", plannedDays is null ? PurchaseFitLevel.Unknown : plannedDays > SlowSellingDays ? PurchaseFitLevel.Unfavorable
                    : plannedDays > TargetSellingDays || confidence == PurchaseConfidence.Low ? PurchaseFitLevel.Review : PurchaseFitLevel.Favorable,
                plannedDays is decimal days ? $"Approx. {pace:0.##} units/day · {days:N0} days for the planned order. {source}."
                    : $"{remainingConfirmed:N0} uncovered customer commitments · no daily sales estimate."),
            new("Stock coverage", hasStockCoverage || (confirmed > 0 && covered >= confirmed) ? PurchaseFitLevel.Unfavorable
                    : stockDays is null && stock > 0 ? PurchaseFitLevel.Unknown : stockDays >= 30 ? PurchaseFitLevel.Review : PurchaseFitLevel.Favorable,
                StockText()),
            new("Trend and season", lateSeason ? PurchaseFitLevel.Unfavorable : trend is null ? PurchaseFitLevel.Unknown
                    : trend < 0 || !fit.TargetSeason.HasValue ? PurchaseFitLevel.Review : PurchaseFitLevel.Favorable,
                (trend.HasValue ? $"{trend.Value:+0.0;-0.0;0.0}% daily pace versus the preceding 60 days. " : "30/90-day trend unavailable. ")
                    + fit.Factors[3].Detail),
            new("Competition", pricePremium is null ? PurchaseFitLevel.Unknown : heavyCompetition ? PurchaseFitLevel.Unfavorable
                    : reliablePrice && evidence.Market.CheaperLot is null ? PurchaseFitLevel.Favorable : PurchaseFitLevel.Review,
                priceReference is decimal marketPrice
                    ? $"{Currency(marketPrice)} from {priceSource} · your price {pricePremium:+0.0;-0.0;0.0}% vs. reference."
                    : $"{(online ? evidence.Market.Sellers : evidence.Market.LocalSellers).GetValueOrDefault():N0} matching available sellers in this scope. No price reference."),
            new("Location and channel", evidence.RegionalCategory is null ? PurchaseFitLevel.Unknown
                    : evidence.RegionalCategory.Orders90 < MinimumOrders ? PurchaseFitLevel.Review : PurchaseFitLevel.Favorable,
                $"{inputs.ChannelLabel} · {evidence.Area ?? "area unspecified"} · "
                    + (evidence.RegionalCategory is { } region ? $"{region.Orders90:N0} recorded category orders in 90 days. " : "Regional order count unavailable. ")
                    + (online ? $"{Currency(outbound)} seller shipping per unit ({Percent(outbound / quote.SellingPrice * 100)} of price) · {inputs.DeliveryDays} days to customers."
                        : views is null ? "Daily store traffic unavailable." : "") + channelTraffic),
            new("Cash exposure", inputs.BuyingBudget is null ? PurchaseFitLevel.Unknown
                    : inputs.BuyingBudget == 0 || share > 25 ? PurchaseFitLevel.Unfavorable : PurchaseFitLevel.Favorable,
                $"{Currency(upfrontOrderCost)} upfront · "
                    + (share is decimal ratio ? $"{Percent(ratio)} of entered buying budget." : inputs.BuyingBudget == 0 ? "No available buying budget." : "Buying budget unavailable.")
                    + (inputs.CashInSlowStock is decimal tied ? $" {Currency(tied)} already in slow stock (your entry)."
                        : evidence.SlowInventory is { } slow ? $" {Currency(slow.KnownValue)} in older stock at recorded cost."
                            + (slow.ProductsWithoutCost > 0 ? $" Costs are missing for {slow.ProductsWithoutCost:N0} products." : "") : "")),
            new("Product and supplier", expiresAtArrival || expiresBeforeLikelySale ? PurchaseFitLevel.Unfavorable
                    : supplierRisk || (inputs.ShelfDaysOnArrival < plannedDays) ? PurchaseFitLevel.Review
                    : inputs.SupplierRating is null || inputs.SupplierOnTimePercent is null ? PurchaseFitLevel.Unknown : PurchaseFitLevel.Favorable,
                $"{Percent(inputs.ReturnRatePercent.GetValueOrDefault())} expected returns"
                    + (inputs.ShelfDaysOnArrival is int shelf ? $" · {shelf} days of shelf life at arrival" : "")
                    + (inputs.SupplierRating is int rating ? $" · supplier {rating}/5" : "")
                    + (inputs.SupplierOnTimePercent is decimal onTime ? $" · {Percent(onTime)} on-time deliveries" : "") + ".")
        };
        var suggestedUncommitted = decision.Units is int units ? Math.Max(0, units - remainingConfirmed) : (int?)null;
        var details = new PurchaseDecisionDetails(inputs, evidence, economics, confidence, source, orders, pace,
            plannedDays, suggestedUncommitted == 0 ? 0m : Days(suggestedUncommitted, pace), stock, recordedStock.HasValue, stockDays, trend,
            priceReference, priceSource, reasons) { UncommittedUnits = uncommittedUnits };
        return baseAssessment with
        {
            Outcome = decision.Outcome,
            SuggestedUnits = decision.Units,
            Reason = decision.Reason,
            Fit = fit with { Factors = reasons, UnitsCoveredByStock = quote.CustomerAcceptsSubstitute && confirmed > 0 ? covered : null },
            Details = details
        };
    }

    private static (decimal? Pace, decimal? Trend, string Source, int? Orders, PurchaseConfidence Confidence)
        Demand(PurchaseForm quote, PurchaseEvidenceSnapshot evidence, bool online)
    {
        if (evidence.Equivalent is { Units90: > 0 } own)
            return FromSample(own, 1, "Recorded deliveries of your equivalent product",
                own.Orders90 < MinimumOrders ? PurchaseConfidence.Low : online ? PurchaseConfidence.High : PurchaseConfidence.Medium);
        if (quote.ComparableUnitsSold30Days is > 0)
            return (quote.ComparableUnitsSold30Days.Value / 30m, null, "Comparable sales entered by you", null, PurchaseConfidence.Low);
        if (evidence.Category is { Units90: > 0, Products90: > 0 } category)
            return FromSample(category, category.Products90,
                evidence.IsRegionalCategory ? "Regional Stock Mind category average per sold product" : "Stock Mind category average per sold product",
                category.Orders90 < MinimumOrders ? PurchaseConfidence.Low : PurchaseConfidence.Medium);
        return (null, null, "No recent sales sample", evidence.Category.Orders90, PurchaseConfidence.Low);
    }

    private static (decimal? Pace, decimal? Trend, string Source, int? Orders, PurchaseConfidence Confidence)
        FromSample(PurchaseSalesSample sample, int products, string source, PurchaseConfidence confidence)
    {
        var recent = sample.Units30 / (30m * products);
        var prior = (sample.Units90 - sample.Units30) / (60m * products);
        var trend = prior > 0 ? (recent - prior) / prior * 100 : (decimal?)null;
        return (recent, trend, source, sample.Orders90, confidence);
    }

    private static decimal? Days(int? units, decimal? pace) => units is int count && pace > 0
        ? decimal.Ceiling(count / pace.Value) : null;

    private static decimal Money(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);
    private static string Currency(decimal value) => $"JOD {value:N2}";
    private static string Percent(decimal value) => value.ToString("0.0", CultureInfo.CurrentCulture) + "%";
}
