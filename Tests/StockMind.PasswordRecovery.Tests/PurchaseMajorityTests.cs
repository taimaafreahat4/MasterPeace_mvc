using StockMind.Models;
using StockMind.Services;
using Xunit;
namespace StockMind.PasswordRecovery.Tests;
public class PurchaseMajorityTests
{
    static PurchaseForm Quote() => new() { ProductName="Jacket", Quantity=200, UnitCost=3, SellingPrice=6,
        SupplierLeadTimeDays=3, TargetSellingSeason=PurchaseSeason.YearRound,
        ComparableProduct="Similar jacket", ComparableUnitsSold30Days=30,
        Planning=new() { Channel=PurchaseChannel.InStore, InboundTotal=0, ReturnRatePercent=0, BuyingBudget=10000 } };
    static FirstPurchaseAssessment Run(PurchaseForm q) => PurchaseDecisionEngine.Evaluate(q,new(2026,12,27),"Store",null,null,null,
        new PurchaseEvidenceSnapshot(null,"Amman",new(0,null,null,null,0,null,null)));
    [Fact] public void FourGoodChecksCanOutweighASoftSellingSpeedWarning()
    { var result=Run(Quote()); Assert.Equal(4,result.Details!.Reasons.Count(f=>f.Level==PurchaseFitLevel.Favorable)); Assert.Equal(PurchaseVerdict.Buy,result.Details.Snapshot!.Verdict); Assert.Equal(200,result.SuggestedUnits); }
    [Fact] public void MajorityNeverOverridesALoss()
    { var q=Quote();q.SellingPrice=2;Assert.Equal(PurchaseVerdict.DoNotBuy,Run(q).Details!.Snapshot!.Verdict); }
    [Fact] public void MajorityNeverOverridesAMissedDeadline()
    { var q=Quote();q.NeededBy=new(2026,12,28);Assert.Equal(PurchaseVerdict.DoNotBuy,Run(q).Details!.Snapshot!.Verdict); }
    [Fact] public void MajorityNeverOverridesTheAffordableQuantity()
    { var q=Quote();q.Planning.BuyingBudget=100;Assert.NotEqual(PurchaseVerdict.Buy,Run(q).Details!.Snapshot!.Verdict);Assert.True(Run(q).SuggestedUnits<200); }
    [Fact] public void MissingDemandDoesNotBecomeAPositiveVote()
    { var q=Quote();q.ComparableUnitsSold30Days=null;Assert.Equal(PurchaseVerdict.DoNotBuy,Run(q).Details!.Snapshot!.Verdict); }
    [Fact] public void ExpiryCannotBeOutvoted()
    { var q=Quote();q.ProductExpires=true;q.Planning.ShelfDaysOnArrival=0;Assert.Equal(PurchaseVerdict.DoNotBuy,Run(q).Details!.Snapshot!.Verdict); }
}
