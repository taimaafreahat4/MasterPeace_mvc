namespace StockMind.Models;

public enum FirstPurchaseOutcome { ValidateDemand, AvoidOrder, Pilot, Proceed, HoldTiming, UseExistingStock, HoldCapital, AvoidRisk }
public enum PurchaseSeason { YearRound, Winter, Spring, Summer, Autumn }
public enum PurchaseFitLevel { Unfavorable, Review, Favorable, Unknown }

public sealed record PurchaseFitFactor(string Label, PurchaseFitLevel Level, string Detail);
public sealed record PurchaseSubstitute(long ProductId, string Name, int? FreeUnits, int? DeliveredLast30Days);

public sealed record PurchaseFit(DateOnly ArrivesOn, DateOnly? NeededBy, PurchaseSeason? TargetSeason,
    DateOnly? SeasonStarts, DateOnly? SeasonEnds, string Location, PurchaseSubstitute? Substitute,
    bool CustomerAcceptsSubstitute, int? UnitsCoveredByStock, IReadOnlyList<PurchaseFitFactor> Factors)
{
    public PurchaseMapPoint? MapPoint { get; init; }
    public string? RecordedAddress { get; init; }
    public string SeasonLabel => TargetSeason switch
    {
        PurchaseSeason.YearRound => "Year-round",
        { } season => season.ToString(),
        _ => "Not specified"
    };
}

public sealed record FirstPurchaseAssessment(FirstPurchaseOutcome Outcome, int? SuggestedUnits, string Reason,
    string? ComparableProduct, int? ComparableUnitsSold30Days, int? ConfirmedCustomerUnits)
{
    internal const int MinimumSellingDays = 14;
    private const int DeliveryBufferDays = 3;
    private const int LongLeadTimeDays = 30;

    public PurchaseFit? Fit { get; init; }
    public PurchaseDecisionDetails? Details { get; init; }

    public string Decision => Details is not null ? Outcome switch
    {
        FirstPurchaseOutcome.Proceed => "Buy the planned quantity",
        FirstPurchaseOutcome.Pilot => "Start with a trial order",
        FirstPurchaseOutcome.ValidateDemand => "Wait for more evidence",
        FirstPurchaseOutcome.AvoidOrder => "Do not buy at this price",
        FirstPurchaseOutcome.HoldTiming => "Wait or change the delivery date",
        FirstPurchaseOutcome.UseExistingStock => "Use existing stock first",
        FirstPurchaseOutcome.HoldCapital => "Buying budget is insufficient",
        FirstPurchaseOutcome.AvoidRisk => "Check expiry before ordering",
        _ => "Do not buy now"
    } : Outcome switch
    {
        FirstPurchaseOutcome.AvoidOrder => "Do not buy at this price",
        FirstPurchaseOutcome.HoldTiming => "Wait or change the delivery date",
        FirstPurchaseOutcome.UseExistingStock => "Use existing stock first",
        FirstPurchaseOutcome.Pilot => "Start with a trial order",
        FirstPurchaseOutcome.Proceed => "Buy the planned quantity",
        _ => "Wait and validate demand"
    };

    public static FirstPurchaseAssessment Evaluate(PurchaseForm form, DateOnly today, string location,
        PurchaseSubstitute? substitute, PurchaseMapPoint? mapPoint = null, string? recordedAddress = null)
    {
        var arrival = today.AddDays(form.SupplierLeadTimeDays);
        var (seasonStart, seasonEnd) = SellingWindow(form.TargetSellingSeason, today);
        var missesDeadline = form.NeededBy is DateOnly deadline && arrival > deadline;
        var tightDelivery = form.NeededBy is DateOnly neededBy && neededBy.DayNumber - arrival.DayNumber < DeliveryBufferDays;
        var unconfirmedLongLead = form.NeededBy is null && form.SupplierLeadTimeDays > LongLeadTimeDays;
        var tooEarly = seasonStart is DateOnly start && arrival < start.AddDays(-MinimumSellingDays);
        var seasonTooShort = seasonEnd is DateOnly end && end.DayNumber - arrival.DayNumber + 1 < MinimumSellingDays;
        var confirmed = form.ConfirmedCustomerUnits.GetValueOrDefault();
        var freeStock = substitute?.FreeUnits;
        var stockCoverage = form.CustomerAcceptsSubstitute && confirmed > 0 && freeStock.HasValue
            ? Math.Min(confirmed, freeStock.Value)
            : (int?)null;
        var netConfirmed = confirmed - stockCoverage.GetValueOrDefault();
        var comparableSales = substitute?.DeliveredLast30Days ?? form.ComparableUnitsSold30Days;
        var remainingComparable = Math.Max(0, comparableSales.GetValueOrDefault() - freeStock.GetValueOrDefault());
        var profit = form.SellingPrice - form.UnitCost;
        var margin = form.SellingPrice > 0 ? profit / form.SellingPrice * 100 : 0;
        var enoughExisting = freeStock is > 0 && (confirmed > 0
            ? stockCoverage == confirmed
            : remainingComparable == 0);

        var fit = new PurchaseFit(arrival, form.NeededBy, form.TargetSellingSeason, seasonStart, seasonEnd,
            location, substitute, form.CustomerAcceptsSubstitute, stockCoverage,
            [
                new("Margin", profit <= 0 ? PurchaseFitLevel.Unfavorable : margin < 15 ? PurchaseFitLevel.Review : PurchaseFitLevel.Favorable,
                    $"Gross margin is {margin:N1}% before shipping, fees, discounts and returns. Below 15% calls for a cost check."),
                new("Demand", netConfirmed >= form.Quantity ? PurchaseFitLevel.Favorable
                        : confirmed > 0 || comparableSales is > 0 ? PurchaseFitLevel.Review : PurchaseFitLevel.Unknown,
                    confirmed > 0 ? $"{confirmed:N0} units requested by customers, as entered by you."
                        : comparableSales is > 0 ? $"{comparableSales:N0} units from {(substitute?.DeliveredLast30Days is > 0 ? "delivered substitute sales" : "your comparable sales entry")}."
                        : "Enter confirmed customer units or check recent sales of a comparable product."),
                new("Delivery", missesDeadline ? PurchaseFitLevel.Unfavorable
                        : tightDelivery || unconfirmedLongLead ? PurchaseFitLevel.Review
                        : form.NeededBy.HasValue ? PurchaseFitLevel.Favorable : PurchaseFitLevel.Unknown,
                    form.NeededBy is DateOnly needed
                        ? $"Arrival {arrival:dd MMM yyyy}. Needed by {needed:dd MMM yyyy}."
                            + (tightDelivery && !missesDeadline ? " Allow less than three days for delays." : "")
                        : unconfirmedLongLead ? $"Estimated arrival {arrival:dd MMM yyyy}. Confirm how long buyers can wait when the lead time exceeds 30 days."
                        : $"Estimated arrival {arrival:dd MMM yyyy}, based on the entered lead time. No deadline entered."),
                new("Season", tooEarly || seasonTooShort ? PurchaseFitLevel.Unfavorable
                        : form.TargetSellingSeason.HasValue ? PurchaseFitLevel.Favorable : PurchaseFitLevel.Unknown,
                    tooEarly ? "Arrival is more than 14 days before the selected selling season."
                        : seasonTooShort ? "Arrival would leave fewer than 14 selling days in the selected season."
                        : seasonStart.HasValue ? $"Selling window {seasonStart:dd MMM yyyy} to {seasonEnd:dd MMM yyyy}."
                        : form.TargetSellingSeason == PurchaseSeason.YearRound ? "You selected year-round selling."
                        : "Choose a selling season if the product is seasonal."),
                new("Stock overlap", enoughExisting ? PurchaseFitLevel.Unfavorable
                        : freeStock is > 0 ? PurchaseFitLevel.Review
                        : freeStock.HasValue ? PurchaseFitLevel.Favorable : PurchaseFitLevel.Unknown,
                    substitute is null ? "No equivalent product was selected for the inventory check."
                        : freeStock is int stock ? $"{stock:N0} unreserved units of {substitute.Name} in the selected stock scope."
                        : $"No stock record for {substitute.Name} in the selected stock scope.")
            ]) { MapPoint = mapPoint, RecordedAddress = recordedAddress };

        FirstPurchaseAssessment Assess(FirstPurchaseOutcome outcome, int? units, string reason)
            => new(outcome, units, reason, form.ComparableProduct?.Trim(), form.ComparableUnitsSold30Days,
                form.ConfirmedCustomerUnits) { Fit = fit };

        if (profit <= 0)
            return Assess(FirstPurchaseOutcome.AvoidOrder, 0,
                "Each sale would leave zero or negative gross profit. Renegotiate the supplier cost or check the selling price.");
        if (enoughExisting)
            return Assess(FirstPurchaseOutcome.UseExistingStock, 0, confirmed > 0
                ? "Unreserved stock of the accepted alternative covers the customer commitments in this scope."
                : "An equivalent product is already available here. Sell it first and review demand before adding more stock.");
        if (missesDeadline || tooEarly || seasonTooShort)
            return Assess(FirstPurchaseOutcome.HoldTiming, 0, missesDeadline
                ? "The supplier estimate misses the date this product is needed. Recheck delivery before placing an order."
                : "The estimated arrival falls outside the practical ordering window for this selling season. Recheck the supplier date.");
        if (netConfirmed > 0 && unconfirmedLongLead)
            return Assess(FirstPurchaseOutcome.HoldTiming, 0,
                "The lead time exceeds 30 days. Confirm that the supplier can deliver within the time your customers can wait.");
        if (netConfirmed >= form.Quantity && margin >= 15)
            return Assess(FirstPurchaseOutcome.Proceed, form.Quantity,
                "The customer commitments entered cover the planned quantity. Verify those commitments, the full unit cost and the supplier date before paying.");
        if (netConfirmed > 0)
            return Assess(FirstPurchaseOutcome.Pilot, Math.Min(form.Quantity, margin < 15 ? Math.Min(netConfirmed, 10) : netConfirmed),
                margin < 15
                    ? "The gross margin is thin. Check your full unit cost before testing with up to 10 of the units customers requested."
                    : "Start with customer commitments still to be filled, up to the quantity in your quote. Check the first batch before buying any extra units.");
        if (remainingComparable > 0)
            return Assess(FirstPurchaseOutcome.Pilot, Math.Min(form.Quantity, Math.Clamp(remainingComparable / 2, 1, 10)),
                "Start with about half the comparable 30-day sales left after available equivalent stock, up to 10 units and your quoted quantity. Check the supplier minimum and full unit cost.");
        return Assess(FirstPurchaseOutcome.ValidateDemand, null,
            "There is too little product-specific demand evidence to justify spending on stock. Ask for a sample or confirm customer interest first.");
    }

    public IReadOnlyDictionary<string, string> FollowUps()
    {
        var steps = new Dictionary<string, string>();
        if (Outcome == FirstPurchaseOutcome.AvoidOrder || Fit?.Factors[0].Level == PurchaseFitLevel.Review)
            steps.Add("cost", "Confirm the landed cost per unit and renegotiate the supplier quote if needed.");
        if (Outcome == FirstPurchaseOutcome.HoldTiming)
            steps.Add("schedule", "Ask the supplier for an arrival date that fits your deadline and selling season.");
        if (Outcome == FirstPurchaseOutcome.HoldCapital)
            steps.Add("budget", "Review the cash available for new purchases and reduce the supplier order.");
        if (Outcome == FirstPurchaseOutcome.AvoidRisk)
            steps.Add("expiry", "Ask for a batch with enough remaining shelf life for the planned sales window.");
        if (Details?.Evidence.Market.CheaperLot is not null)
            steps.Add("compare", "Compare the listed surplus lot with your quote after delivery and inspection costs.");
        if (Fit?.Substitute is not null)
            steps.Add("stock", "Verify the alternative's unreserved inventory in your chosen location and check buyer acceptance.");
        if (ConfirmedCustomerUnits is > 0)
            steps.Add("commitments", "Confirm the quantities and expected selling price with the customers who requested this item.");
        else
            steps.Add("interest", "Check whether customers at this location would buy the new item at the expected selling price.");
        if (Outcome is FirstPurchaseOutcome.Pilot or FirstPurchaseOutcome.Proceed)
            steps.Add("supplier", "Confirm the minimum order quantity and get the delivery date in writing.");
        return steps;
    }

    private static (DateOnly? Start, DateOnly? End) SellingWindow(PurchaseSeason? season, DateOnly today)
    {
        var firstMonth = season switch
        {
            PurchaseSeason.Winter => 12,
            PurchaseSeason.Spring => 3,
            PurchaseSeason.Summer => 6,
            PurchaseSeason.Autumn => 9,
            _ => 0
        };
        if (firstMonth == 0) return (null, null);
        var start = new DateOnly(today.Year, firstMonth, 1);
        var previous = start.AddYears(-1);
        if (today < previous.AddMonths(3)) start = previous;
        if (today >= start.AddMonths(3)) start = start.AddYears(1);
        return (start, start.AddMonths(3).AddDays(-1));
    }
}
