using StockMind.Models;

namespace StockMind.Services;

public static class PurchaseReportCopy
{
    public static string Status(PurchaseFitLevel level) => level switch
    {
        PurchaseFitLevel.Favorable => "Good",
        PurchaseFitLevel.Review => "Check this",
        PurchaseFitLevel.Unfavorable => "Not good",
        _ => "Not enough info"
    };

    public static string Confidence(PurchaseConfidence confidence) => confidence switch
    {
        PurchaseConfidence.Low => "Limited sales data",
        PurchaseConfidence.Medium => "Some sales data",
        _ => "Strong sales data"
    };

    public static string SalesSource(PurchaseDecisionDetails details) => details.DemandSource switch
    {
        "Recorded deliveries of your equivalent product" => "Past sales of a similar item in your shop.",
        "Comparable sales entered by you" => "Sales of a similar item you entered.",
        "Regional Stock Mind category average per sold product" => "Average sales per item on Stock Mind for this type of product in your area.",
        "Stock Mind category average per sold product" => "Average sales per item on Stock Mind for this type of product.",
        "No recent sales sample" => "There are no recent sales to use for this estimate.",
        _ => details.DemandSource
    };

    public static string? DecisionReason(PurchaseAnalysisReport report)
    {
        var assessment = report.FirstPurchase;
        if (assessment is null) return null;
        if (assessment.Outcome == FirstPurchaseOutcome.HoldTiming && report.Fit is { } fit)
        {
            if (fit.NeededBy is DateOnly neededBy && fit.ArrivesOn > neededBy)
                return $"The order would arrive on {Date(fit.ArrivesOn)}. You need it by {Date(neededBy)}.";
            if (fit.SeasonStarts is DateOnly start && fit.ArrivesOn < start.AddDays(-FirstPurchaseAssessment.MinimumSellingDays))
                return $"The order would arrive on {Date(fit.ArrivesOn)}. That’s too early for your selling season, which starts on {Date(start)}.";
            if (fit.SeasonEnds is DateOnly end && end.DayNumber - fit.ArrivesOn.DayNumber + 1 < FirstPurchaseAssessment.MinimumSellingDays)
                return $"The order would arrive on {Date(fit.ArrivesOn)}, leaving too little time to sell before the season ends on {Date(end)}.";
        }
        if (report.Details is not { } details) return assessment.Reason;

        return assessment.Outcome switch
        {
            FirstPurchaseOutcome.AvoidOrder => $"After costs, your profit would be {Percent(details.Economics.MarginPercent)} of the selling price. This check needs at least {PurchaseDecisionEngine.MinimumMargin}%.",
            FirstPurchaseOutcome.UseExistingStock when report.Fit?.UnitsCoveredByStock is > 0
                && report.Fit.UnitsCoveredByStock == assessment.ConfirmedCustomerUnits =>
                    $"The {report.Fit.UnitsCoveredByStock:N0} similar items you have can fill your confirmed customer requests.",
            FirstPurchaseOutcome.UseExistingStock =>
                $"You already have similar items for about {details.StockDays:N0} days of sales. Use that stock first.",
            FirstPurchaseOutcome.HoldCapital => $"One item costs {Money(details.Economics.LandedUnitCost)} with shipping in. That is more than {PurchaseDecisionEngine.MaximumCapitalShare:P0} of your buying budget.",
            FirstPurchaseOutcome.ValidateDemand => "Check how many customers would buy this item before you place an order.",
            _ => assessment.Reason
        };
    }

    public static IReadOnlyList<PurchaseFitFactor> Checks(PurchaseAnalysisReport report)
    {
        if (report.Fit is not { } fit) return [];
        if (report.Details is not { } details) return fit.Factors;
        var inputs = details.Inputs;
        var profit = details.Economics.NetPerUnit;
        var remainingRequests = Math.Max(0, (report.FirstPurchase?.ConfirmedCustomerUnits ?? 0) - (fit.UnitsCoveredByStock ?? 0));

        return fit.Factors.Select(factor => factor.Label switch
        {
            "Net margin" => With(factor, "Your profit", (profit < 0 ? $"You could lose {Money(-profit)} per item after costs."
                : $"You could make {Money(profit)} per item after costs.") +
                $" That is {Percent(details.Economics.MarginPercent)} of the selling price. The minimum is {PurchaseDecisionEngine.MinimumMargin}%."),
            "Selling speed" when details.UncommittedUnits is int remaining && report.Quantity is int planned && remaining < planned =>
                With(factor, "How fast it sells", $"Customer requests you entered cover {planned - remaining:N0} of {planned:N0} planned units."
                    + (remaining == 0 ? " No additional sales are needed if those requests become completed purchases. Verify the requests and delivery dates."
                        : details.PlannedSaleDays is decimal restDays ? $" At the comparison sales pace, the remaining {remaining:N0} units could take about {restDays:N0} days to sell."
                        : $" There is not enough sales data to estimate how long the remaining {remaining:N0} units would take to sell.")),
            "Selling speed" => With(factor, "How fast it sells", details.PlannedSaleDays is decimal days
                ? $"At about {Items(details.DailyPace.GetValueOrDefault())} a day, the full order could take {days:N0} {(days == 1 ? "day" : "days")} to sell."
                : (remainingRequests > 0 ? $"Customers have asked for {remainingRequests:N0} items you still need to supply. " : "")
                    + "There’s too little sales data to tell how fast this order would sell."),
            "Stock coverage" => With(factor, "Stock you already have",
                (details.StockIsRecorded ? "Your stock records show " : "Based on what you entered, you have ") +
                (details.StockUnits == 0 ? "no similar items available to sell."
                    : $"{details.StockUnits:N0} similar items available to sell." +
                        (details.StockDays is decimal stockDays ? $" That could cover about {stockDays:N0} days of sales." : ""))),
            "Trend and season" => With(factor, "Season and demand", SeasonText(fit, details.TrendPercent)),
            "Competition" => With(factor, "Other sellers’ prices", PriceText(report, details)),
            "Location and channel" => With(factor, "Where you sell", LocationText(report, details)),
            "Cash exposure" => With(factor, "Your buying budget", BudgetText(report, details)),
            "Product and supplier" => With(factor, "Product and supplier",
                (inputs.ReturnRatePercent is decimal rate ? $"You expect {Percent(rate)} of items to be returned." : "") +
                (inputs.SupplierRating is int rating ? $" You rated the supplier {rating} out of 5." : "") +
                (inputs.SupplierOnTimePercent is decimal onTime ? $" You expect {Percent(onTime)} of deliveries to arrive on time." : "") +
                (inputs.ShelfDaysOnArrival is int shelf ? $" The items have {shelf:N0} days left before they expire when they arrive." : "")),
            _ => factor
        }).ToArray();

        static PurchaseFitFactor With(PurchaseFitFactor factor, string heading, string text) =>
            factor with { Label = heading, Detail = text.Trim() };
    }

    private static string SeasonText(PurchaseFit fit, decimal? trend)
    {
        var timing = fit switch
        {
            { NeededBy: DateOnly deadline } when fit.ArrivesOn > deadline => $"The order would arrive after you need it on {Date(deadline)}.",
            { SeasonStarts: DateOnly start } when fit.ArrivesOn < start.AddDays(-FirstPurchaseAssessment.MinimumSellingDays) =>
                $"The order would arrive well before your season starts on {Date(start)}.",
            { SeasonEnds: DateOnly end } when fit.ArrivesOn > end => $"The order would arrive after the season ends on {Date(end)}.",
            { SeasonEnds: DateOnly end } when end.DayNumber - fit.ArrivesOn.DayNumber + 1 < FirstPurchaseAssessment.MinimumSellingDays =>
                $"You would have too little time to sell before the season ends on {Date(end)}.",
            { SeasonStarts: DateOnly first, SeasonEnds: DateOnly last } => $"Your selling season runs from {Date(first)} to {Date(last)}.",
            { TargetSeason: PurchaseSeason.YearRound } => "You sell this kind of product all year.",
            _ => "You haven’t picked a selling season."
        };
        var sales = trend switch
        {
            > 0 => $"Average daily sales rose {Percent(trend.Value)} in the last 30 days compared with the previous 60 days.",
            < 0 => $"Average daily sales fell {Percent(-trend.Value)} in the last 30 days compared with the previous 60 days.",
            0 => "Average daily sales stayed the same across the two periods.",
            _ => "There’s too little sales data to tell if demand is rising or falling."
        };
        return $"{timing} {sales}";
    }

    private static string PriceText(PurchaseAnalysisReport report, PurchaseDecisionDetails details)
    {
        if (details.MarketPrice is not > 0 || report.Price is not decimal price)
            return "There’s no matching price to compare with yours.";
        var marketPrice = details.MarketPrice.Value;
        var reference = details.MarketPriceSource == "your local price check"
            ? $"You entered {Money(marketPrice)} as the price in local shops."
            : $"The middle price across matching Stock Mind sellers was {Money(marketPrice)}.";
        var difference = (price - marketPrice) / marketPrice * 100;
        return $"{reference} Your price of {Money(price)} is " + (difference == 0
            ? "the same." : $"{Percent(Math.Abs(difference))} {(difference < 0 ? "lower" : "higher")}.");
    }

    private static string LocationText(PurchaseAnalysisReport report, PurchaseDecisionDetails details)
    {
        var inputs = details.Inputs;
        var online = inputs.Channel == PurchaseChannel.StockMind;
        var area = details.Evidence.Area is { Length: > 0 } name ? $" in {name}" : "";
        var text = online ? $"You plan to sell online on Stock Mind{area}." : $"You plan to sell in a shop{area}.";
        if (details.Evidence.RegionalCategory is { } region)
            text += $" Stock Mind recorded {region.Orders90:N0} orders for this type of item in your area over 90 days.";
        if (online && inputs.DeliveryDays is int deliveryDays)
            text += $" You entered {Money(details.Economics.DeliveryPerUnit)} to ship each item and about {deliveryDays:N0} days for delivery.";
        var visits = online ? inputs.DailyProductViews : report.Scenario?.StoreVisitorsPerDay ?? report.Analysis.VisitorsPerDay;
        if (visits is int views && inputs.ConversionPercent is decimal conversion)
            text += $" With {views:N0} daily {(online ? "views" : "visitors")} and your {Percent(conversion)} buying estimate, the plan allows up to {Items(views * conversion / 100)} per day.";
        else if (!online && visits is int traffic)
            text += $" You entered {traffic:N0} shop visitors per day.";
        return text;
    }

    private static string BudgetText(PurchaseAnalysisReport report, PurchaseDecisionDetails details)
    {
        var text = $"You’d pay {Money(report.Investment.GetValueOrDefault())} up front.";
        if (details.Economics.CapitalSharePercent is decimal share)
            text += $" That uses {Percent(share)} of your buying budget. The limit for one order is {PurchaseDecisionEngine.MaximumCapitalShare:P0}.";
        else
            text += details.Inputs.BuyingBudget == 0 ? " You entered a buying budget of zero." : " You haven’t entered a buying budget.";

        if (details.Inputs.CashInSlowStock is decimal tied)
            text += $" You also have {Money(tied)} tied up in slow-selling items, based on what you entered.";
        else if (details.Evidence.SlowInventory is { } slow)
            text += $" Your records show {Money(slow.KnownValue)} tied up in older stock."
                + (slow.ProductsWithoutCost > 0 ? $" {slow.ProductsWithoutCost:N0} items are missing a purchase cost." : "");
        return text;
    }

    private static string Date(DateOnly date) => date.ToString("d MMM yyyy");
    private static string Items(decimal count) => $"{count:0.##} {(count == 1 ? "item" : "items")}";
    private static string Money(decimal value) => $"JOD {value:N2}";
    private static string Percent(decimal value) => $"{value:0.#}%";
}
