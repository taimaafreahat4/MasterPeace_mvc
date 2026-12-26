using StockMind.Models;
using StockMind.Services;
using Xunit;
namespace StockMind.PasswordRecovery.Tests;
public class PurchasePolicyTests
{
    static readonly DateOnly Today=new(2026,12,25);
    static PurchaseForm Quote(int units=100)=>new(){ProductName="Coat",Quantity=units,UnitCost=3,SellingPrice=6,SupplierLeadTimeDays=7,Planning=new(){Channel=PurchaseChannel.InStore,InboundTotal=0,ReturnRatePercent=0}};
    static PurchasePolicyResult Run(PurchaseForm q,decimal? pace=2,PurchaseConfidence confidence=PurchaseConfidence.Medium,DateOnly? deadline=null,int? season=null)
        => PurchaseDecisionPolicy.Decide(q,PurchaseQuoteCalculator.Calculate(q).Economics,pace,confidence,Today,Today.AddDays(q.SupplierLeadTimeDays),deadline,season,new());
    [Fact] public void FullOrder(){var r=Run(Quote());Assert.Equal(PurchaseVerdict.Buy,r.Verdict);Assert.Equal(100,r.Units);}
    [Fact] public void BudgetLimitsQuantity(){var q=Quote(150);q.Planning.BuyingBudget=1200;var r=Run(q);Assert.Equal(PurchaseVerdict.TrialOrder,r.Verdict);Assert.Equal(100,r.Units);Assert.Equal("BUDGET",r.Code);}
    [Fact] public void LowMargin(){var q=Quote();q.UnitCost=5.7m;Assert.Equal("LOW_MARGIN",Run(q).Code);}
    [Fact] public void LateArrival(){Assert.Equal("LATE_ARRIVAL",Run(Quote(),deadline:Today.AddDays(2)).Code);}
    [Fact] public void ExcessiveMinimum(){var q=Quote();q.Planning.MinimumOrderQuantity=90;Assert.Equal("MOQ_TOO_HIGH",Run(q,.1m).Code);}
    [Fact] public void NoDemand(){Assert.Equal("NO_DEMAND_DATA",Run(Quote(),null).Code);}
    [Fact] public void SellingSeasonCaps(){var r=Run(Quote(),2,season:20);Assert.Equal(40,r.Units);Assert.Equal("SELLING_TIME",r.Code);}
    [Fact] public void OrderLaterKeepsUnits(){var deadline=Today.AddDays(90);var r=Run(Quote(),deadline:deadline);Assert.Equal(PurchaseVerdict.Wait,r.Verdict);Assert.Equal(100,r.Units);Assert.Equal(deadline.AddDays(-14),r.OrderOn);}
    [Fact] public void LowConfidencePreventsFullBuy(){Assert.Equal(PurchaseVerdict.TrialOrder,Run(Quote(),confidence:PurchaseConfidence.Low).Verdict);}
    [Fact] public void ExactMarginBoundary(){var q=Quote();q.UnitCost=5.4m;Assert.Equal(PurchaseVerdict.Buy,Run(q).Verdict);}
    [Fact] public void ExactFullRatio(){Assert.Equal(PurchaseVerdict.Buy,Run(Quote(),90m/67).Verdict);}
    [Fact] public void SupportingFieldsDoNotChangeVerdict(){var q=Quote();var baseline=Run(q);q.Planning.SupplierRating=1;q.Planning.SupplierOnTimePercent=1;q.Planning.LocalComparablePrice=1;q.Planning.CashInSlowStock=100000;Assert.Equal(baseline.Verdict,Run(q).Verdict);}
}
