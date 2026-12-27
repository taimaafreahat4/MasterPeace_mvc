using StockMind.Models;

namespace StockMind.Services;

public sealed class PurchaseDecisionOptions
{
    public decimal MinMargin { get; set; } = 10;
    public decimal MaxOrderBudgetShare { get; set; } = 25;
    public int SellWindowDays { get; set; } = 60;
    public int MaxSellDays { get; set; } = 180;
    public int OrderBufferDays { get; set; } = 7;
    public int EarlyMarginDays { get; set; } = 14;
    public decimal FullOrderRatio { get; set; } = .9m;
    public decimal MoqTolerance { get; set; } = 1.5m;
    public decimal DefaultReturnsPercent { get; set; } = 5;
    public Dictionary<int,decimal> CategoryReturnsPercent { get; set; } = [];
}
public sealed record PurchaseRuleTrace(string Rule, bool Passed, string Numbers);
public sealed record PurchasePolicyResult(PurchaseVerdict Verdict, int Units, PurchaseReason Reason,
    string Code, DateOnly? OrderOn, IReadOnlyList<PurchaseRuleTrace> Trace);

/// <summary>Pure ordered rules. Confidence assumes recorded delivered sales = high,
/// comparable/traffic/confirmed customers = medium, otherwise low. Missing pace
/// contributes zero demand and skips selling-duration checks. Store inventory is excluded.</summary>
public static class PurchaseDecisionPolicy
{
    public static PurchasePolicyResult Decide(PurchaseForm q, PurchaseEconomics economics,
        decimal? dailyPace, PurchaseConfidence confidence, DateOnly today, DateOnly arrival,
        DateOnly? deadline, int? seasonDays, PurchaseDecisionOptions o)
    {
        var trace = new List<PurchaseRuleTrace>();
        PurchasePolicyResult Result(PurchaseVerdict verdict, int units, PurchaseReason reason, string code, DateOnly? order = null)
            => new(verdict, units, reason, code, order, trace.ToArray());
        bool Check(string rule, bool passed, string numbers) { trace.Add(new(rule,passed,numbers)); return passed; }
        if (!Check("LOW_MARGIN", economics.MarginPercent >= o.MinMargin && economics.NetPerUnit > 0,
            $"{economics.MarginPercent:0.##}% >= {o.MinMargin}%; profit {economics.NetPerUnit:0.##}"))
            return Result(PurchaseVerdict.DoNotBuy,0,PurchaseReason.Margin,"LOW_MARGIN");
        if (!Check("LATE_ARRIVAL", !deadline.HasValue || arrival <= deadline,
            $"Arrival {arrival:yyyy-MM-dd}; deadline {deadline:yyyy-MM-dd}"))
            return Result(PurchaseVerdict.DoNotBuy,0,PurchaseReason.Deadline,"LATE_ARRIVAL");
        var pace = Math.Max(0,dailyPace ?? 0);
        var confirmed = q.ConfirmedCustomerUnits.GetValueOrDefault();
        var demand = pace * (q.SupplierLeadTimeDays + o.SellWindowDays) + confirmed;
        var budget = q.Planning.BuyingBudget is decimal cash ? cash * o.MaxOrderBudgetShare / 100 / economics.LandedUnitCost : decimal.MaxValue;
        var shelf = q.ProductExpires ? pace * q.Planning.ShelfDaysOnArrival.GetValueOrDefault() : decimal.MaxValue;
        var units = (int)Math.Max(0,Math.Floor(Math.Min(q.Quantity,Math.Min(demand,Math.Min(budget,shelf)))));
        var code = budget < Math.Min(demand,q.Quantity) && budget <= shelf ? "BUDGET"
            : shelf < Math.Min(demand,q.Quantity) ? "SHELF_LIFE" : "DEMAND";
        trace.Add(new("QUANTITY",units>0,$"demand {demand:0.##}; budget cap {(budget==decimal.MaxValue ? "n/a":budget.ToString("0.##"))}; shelf cap {(shelf==decimal.MaxValue ? "n/a":shelf.ToString("0.##"))}; q {units}"));
        bool Minimum()
        {
            if (q.Planning.MinimumOrderQuantity is not int moq || units >= moq) return true;
            var fits = moq <= Math.Min(q.Quantity,Math.Min(budget,Math.Min(shelf,o.MoqTolerance*demand)));
            Check("MOQ_TOO_HIGH",fits,$"MOQ {moq}; demand {demand:0.##}; tolerance {o.MoqTolerance}");
            if(fits) units=moq;
            return fits;
        }
        if(!Minimum()) return Result(PurchaseVerdict.DoNotBuy,0,PurchaseReason.Minimum,"MOQ_TOO_HIGH");
        var allowed = Math.Max(0,Math.Min(seasonDays ?? o.MaxSellDays,o.MaxSellDays));
        for(var i=0;i<3 && pace>0 && (units-confirmed)/pace>allowed;i++)
        {
            units=(int)Math.Floor(pace*allowed); code="SELLING_TIME";
            Check("SELLING_TIME",false,$"Allowed {allowed} days; reduced q {units}");
            if(!Minimum() || (units-confirmed)/pace>allowed)
                return Result(PurchaseVerdict.DoNotBuy,0,PurchaseReason.Minimum,"MOQ_TOO_HIGH");
        }
        Check("SELLING_TIME",true,pace>0 ? $"{Math.Max(0,units-confirmed)/pace:0.##} days <= {allowed}" : "No pace: skipped");
        if(units<=0) return Result(PurchaseVerdict.DoNotBuy,0,code=="BUDGET" ? PurchaseReason.Budget : PurchaseReason.MissingDemand,pace==0 && confirmed==0 ? "NO_DEMAND_DATA":code);
        var verdict = units>=o.FullOrderRatio*q.Quantity && confidence>=PurchaseConfidence.Medium ? PurchaseVerdict.Buy:PurchaseVerdict.TrialOrder;
        if(verdict==PurchaseVerdict.Buy) units=q.Quantity;
        Check("FULL_ORDER",verdict==PurchaseVerdict.Buy,$"q {units}; planned {q.Quantity}; ratio {o.FullOrderRatio}; confidence {confidence}");
        if(deadline is DateOnly target)
        {
            var order=target.AddDays(-q.SupplierLeadTimeDays-o.OrderBufferDays);
            if(!Check("TIMING",today>=order.AddDays(-o.EarlyMarginDays),$"Order on {order:yyyy-MM-dd}; buffer {o.OrderBufferDays}"))
                return Result(PurchaseVerdict.Wait,units,PurchaseReason.Early,"TIMING",order);
        }
        return Result(verdict,units,verdict==PurchaseVerdict.Buy ? PurchaseReason.Ready:code=="BUDGET"?PurchaseReason.Budget:PurchaseReason.Trial,
            verdict==PurchaseVerdict.Buy?"ALL_PASSED":code);
    }
}
