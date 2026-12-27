using StockMind.Models;

namespace StockMind.Services;

public static class PurchaseDecisionEngine
{
    public const int MinimumOrders = 30;
    public const decimal MinimumMargin = 10;
    public const decimal DefaultConversionPercent = 1;
    internal const decimal MaximumCapitalShare = PurchaseQuoteCalculator.BudgetLimit;
    private const int TrialSellingDays = 60;
    private const int OrderBufferDays = 7;
    public const int EngineVersion = 4;

    public static FirstPurchaseAssessment Evaluate(PurchaseForm quote, DateOnly today, string location,
        PurchaseSubstitute? substitute, PurchaseMapPoint? point, string? address, PurchaseEvidenceSnapshot evidence, PurchaseDecisionOptions? options = null)
    {
        var input = quote.Planning;
        var online = input.Channel == PurchaseChannel.StockMind;
        var fit = FirstPurchaseAssessment.Evaluate(quote, today, location, substitute, point, address).Fit!;
        var totals = PurchaseQuoteCalculator.Calculate(quote);
        var economics = totals.Economics;
        var confirmed = quote.ConfirmedCustomerUnits.GetValueOrDefault();
        // Inventory in the seller's store is deliberately outside this new-product decision.
        var committed = Math.Max(0, confirmed);
        var uncommitted = Math.Max(0, quote.Quantity - committed);
        var traffic = online ? input.DailyProductViews : quote.VisitorsPerDay;
        decimal? conversion = traffic is null ? null : input.ConversionPercent ?? DefaultConversionPercent;
        var trafficRate = traffic * conversion is decimal projected ? new Rate(projected, 100) : null;
        var manualRate = quote.ComparableUnitsSold30Days is int manual ? new Rate(manual, 30) : null;
        decimal? trafficPace = trafficRate?.PerDay;
        decimal? manualPace = manualRate?.PerDay;
        var delivered = evidence.Equivalent is { Units30: > 0 } ? evidence.Equivalent : null;
        var source = PurchasePaceSource.None;
        Rate? rate = null;
        // Use the comparable-product sales the seller entered first. If absent, a
        // seller-selected equivalent product can provide a product-level reference.
        if (manualRate is not null) (rate, source) = (manualRate, PurchasePaceSource.Comparable);
        else if (delivered is not null)
            (rate, source) = (new Rate(delivered.Units30, 30), PurchasePaceSource.Equivalent);
        if (rate is null && trafficRate is not null) (rate, source) = (trafficRate, PurchasePaceSource.Traffic);
        var pace = rate?.PerDay;
        var comparisons = source switch
        {
            PurchasePaceSource.Equivalent or PurchasePaceSource.Category => new[] { manualPace, trafficPace },
            PurchasePaceSource.Comparable => [trafficPace],
            _ => []
        };
        var compared = comparisons.FirstOrDefault(value => Diverges(pace, value));
        var conflict = compared.HasValue;
        var plannedDays = Days(uncommitted, rate);
        var confidence = source == PurchasePaceSource.Equivalent
            ? delivered is { Orders90: >= MinimumOrders } ? PurchaseConfidence.High : PurchaseConfidence.Medium
            : PurchaseConfidence.Low;

        var customerArrival = fit.ArrivesOn.AddDays(online ? input.DeliveryDays.GetValueOrDefault() : 0);
        var late = quote.NeededBy is DateOnly deadline && customerArrival > deadline;
        var sellingStart = fit.SeasonStarts is DateOnly start && start > customerArrival ? start : customerArrival;
        var window = fit.SeasonEnds is DateOnly end ? Math.Max(0, end.DayNumber - sellingStart.DayNumber + 1) : 180;
        if (input.ShelfDaysOnArrival is int shelf)
            window = Math.Min(window, Math.Max(0, shelf - (sellingStart.DayNumber - fit.ArrivesOn.DayNumber)));
        DateOnly? orderLater = null;
        var timingTarget = fit.SeasonStarts is DateOnly season && (quote.NeededBy is null || season < quote.NeededBy)
            ? season : quote.NeededBy;
        if (timingTarget is DateOnly target && target.DayNumber - customerArrival.DayNumber > 30)
            orderLater = target.AddDays(-quote.SupplierLeadTimeDays - (online ? input.DeliveryDays.GetValueOrDefault() : 0) - OrderBufferDays);

        var tooSlow = window == 0 || plannedDays > window || (pace == 0 && uncommitted > 0);
        var affordable = PurchaseQuoteCalculator.AffordableUnits(quote);
        var maxByPace = Math.Floor(rate?.SalesIn(window) ?? 0) + committed;
        var trialTarget = Math.Max(committed, Math.Ceiling(rate?.SalesIn(TrialSellingDays) ?? 0));
        var maximum = Math.Min(quote.Quantity, Math.Min(affordable, maxByPace));
        var trial = (int)Math.Min(trialTarget, maximum);
        var budgetRequiresReduction = affordable < quote.Quantity;
        var supplierRisk = input.SupplierRating < 3 || input.SupplierOnTimePercent < 80;
        var marketPrice = online ? evidence.Market.MedianPrice : input.LocalComparablePrice ?? evidence.Market.LocalMedianPrice;
        var marketSource = online ? "matching Stock Mind listings" : input.LocalComparablePrice.HasValue
            ? "your local price check" : "matching local Stock Mind listings";
        var costlyOffer = marketPrice is > 0 && quote.SellingPrice > marketPrice * 1.10m;
        var weakEvidence = confidence == PurchaseConfidence.Low && committed < quote.Quantity;
        var expiration = input.ShelfDaysOnArrival.HasValue && window == 0;
        var insufficientDemand = (pace is null or <= 0) && committed < quote.Quantity;

        var trend = delivered is { } sample && sample.Units90 > sample.Units30
            ? (sample.Units30 / 30m / ((sample.Units90 - sample.Units30) / 60m) - 1) * 100 : (decimal?)null;
        var checks = new[]
        {
            Factor("Net margin", economics.MarginPercent < MinimumMargin || economics.NetPerUnit <= 0 ? PurchaseFitLevel.Unfavorable : PurchaseFitLevel.Favorable),
            Factor("Selling speed", tooSlow ? PurchaseFitLevel.Unfavorable : plannedDays is null ? PurchaseFitLevel.Unknown
                : conflict || weakEvidence ? PurchaseFitLevel.Review : PurchaseFitLevel.Favorable),
            Factor("Trend and season", late || window == 0 ? PurchaseFitLevel.Unfavorable
                : orderLater.HasValue || trend < 0 ? PurchaseFitLevel.Review
                : quote.TargetSellingSeason is null && quote.NeededBy is null ? PurchaseFitLevel.Unknown : PurchaseFitLevel.Favorable),
            Factor("Competition", marketPrice is null ? PurchaseFitLevel.Unknown
                : costlyOffer || evidence.Market.CheaperLot is not null ? PurchaseFitLevel.Review : PurchaseFitLevel.Favorable),
            Factor("Location and channel", evidence.Area is null && traffic is null ? PurchaseFitLevel.Unknown
                : source == PurchasePaceSource.Traffic ? PurchaseFitLevel.Review : PurchaseFitLevel.Favorable),
            Factor("Cash exposure", input.BuyingBudget is null ? PurchaseFitLevel.Unknown
                : budgetRequiresReduction ? PurchaseFitLevel.Unfavorable : PurchaseFitLevel.Favorable),
            Factor("Product and supplier", expiration ? PurchaseFitLevel.Unfavorable
                : supplierRisk ? PurchaseFitLevel.Review : input.SupplierRating is null && input.SupplierOnTimePercent is null
                    ? PurchaseFitLevel.Unknown : PurchaseFitLevel.Favorable)
        };

        (PurchaseVerdict Verdict, PurchaseReason Reason, int Units, FirstPurchaseOutcome Outcome) Decide()
        {
            if (economics.MarginPercent < MinimumMargin || quote.SellingPrice < economics.LandedUnitCost)
                return (PurchaseVerdict.DoNotBuy, PurchaseReason.Margin, 0, FirstPurchaseOutcome.AvoidOrder);
            if (late)
                return (PurchaseVerdict.DoNotBuy, PurchaseReason.Deadline, 0, FirstPurchaseOutcome.HoldTiming);
            if (expiration)
                return (PurchaseVerdict.DoNotBuy, PurchaseReason.Expiry, 0, FirstPurchaseOutcome.AvoidRisk);
            if (affordable == 0)
                return (PurchaseVerdict.DoNotBuy, PurchaseReason.Budget, 0, FirstPurchaseOutcome.HoldCapital);
            if (insufficientDemand && committed == 0)
                return (PurchaseVerdict.DoNotBuy, PurchaseReason.MissingDemand, 0, FirstPurchaseOutcome.ValidateDemand);
            if (orderLater.HasValue && !tooSlow && !budgetRequiresReduction && !insufficientDemand)
                return (PurchaseVerdict.Wait, PurchaseReason.Early, 0, FirstPurchaseOutcome.HoldTiming);
            // Majority support can outweigh a soft warning, but never a hard loss,
            // deadline, expiry, unsupported demand or the affordable quantity cap.
            var good = checks.Count(check => check.Level == PurchaseFitLevel.Favorable);
            var limitedWindow = quote.ProductExpires || quote.TargetSellingSeason is PurchaseSeason.Winter or PurchaseSeason.Spring or PurchaseSeason.Summer or PurchaseSeason.Autumn;
            if (good >= 4 && !budgetRequiresReduction && !insufficientDemand
                && !(limitedWindow && tooSlow) && !(input.SupplierRating < 2 || input.SupplierOnTimePercent < 50))
                return (PurchaseVerdict.Buy, PurchaseReason.Ready, quote.Quantity, FirstPurchaseOutcome.Proceed);
            if (tooSlow || budgetRequiresReduction || weakEvidence || conflict || costlyOffer || supplierRisk || insufficientDemand)
            {
                if (trial <= 0)
                    return (PurchaseVerdict.DoNotBuy, PurchaseReason.SlowOrder, 0, FirstPurchaseOutcome.AvoidOrder);
                if (PurchaseQuoteCalculator.Calculate(quote, trial).Economics.MarginPercent < MinimumMargin)
                    return (PurchaseVerdict.DoNotBuy, PurchaseReason.TrialMargin, 0, FirstPurchaseOutcome.AvoidOrder);
                var reason = tooSlow ? PurchaseReason.SlowOrder : budgetRequiresReduction ? PurchaseReason.Budget : PurchaseReason.Trial;
                return (PurchaseVerdict.TrialOrder, reason, trial, FirstPurchaseOutcome.Pilot);
            }
            return (PurchaseVerdict.Buy, PurchaseReason.Ready, quote.Quantity, FirstPurchaseOutcome.Proceed);
        }

        var decision = Decide();
        var snapshot = new PurchaseSnapshot(EngineVersion, totals, decision.Verdict, decision.Reason,
            decision.Units, decision.Units > 0 ? PurchaseQuoteCalculator.Calculate(quote, decision.Units).Economics.UpfrontOrderCost : null,
            source, compared, conflict, traffic, conversion, traffic.HasValue && !input.ConversionPercent.HasValue,
            window, customerArrival, orderLater);
        var details = new PurchaseDecisionDetails(input, evidence, economics, confidence, source.ToString(), delivered?.Orders90,
            pace, plannedDays, decision.Units > 0 ? Days(Math.Max(0, decision.Units - committed), rate) : null,
            trend, marketPrice, marketSource, checks)
        { Snapshot = snapshot, UncommittedUnits = uncommitted };
        return new FirstPurchaseAssessment(decision.Outcome, decision.Units, decision.Reason.ToString(),
            quote.ComparableProduct?.Trim(), quote.ComparableUnitsSold30Days, quote.ConfirmedCustomerUnits)
        {
            Details = details,
            Fit = fit with { Factors = checks }
        };
    }

    private static bool Diverges(decimal? a, decimal? b) => a.HasValue && b.HasValue && Math.Max(a.Value, b.Value) > 3 * Math.Min(a.Value, b.Value);
    private static decimal? Days(int? units, Rate? rate) => units == 0 ? 0
        : units is int count && rate is { Units: > 0 } ? count * rate.Days / rate.Units : null;
    private sealed record Rate(decimal Units, decimal Days)
    {
        public decimal PerDay => SalesIn(1);
        public decimal SalesIn(int days) => Units * days / Days;
    }
    private static PurchaseFitFactor Factor(string label, PurchaseFitLevel level) => new(label, level, "");
}
