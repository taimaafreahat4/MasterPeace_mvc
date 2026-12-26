using StockMind.Models;
using StockMind.Services;
using Xunit;

namespace StockMind.PasswordRecovery.Tests;

public sealed class PurchaseDecisionTests
{
    private static readonly DateOnly Today = new(2026, 12, 16);
    private static PurchaseForm Quote(int quantity = 10) => new() {
        ProductName = "Test product", Quantity = quantity, UnitCost = 3, SellingPrice = 6,
        SupplierLeadTimeDays = 7, TargetSellingSeason = PurchaseSeason.YearRound,
        Planning = new() { Channel = PurchaseChannel.InStore, InboundTotal = 0,
            ReturnRatePercent = 0, BuyingBudget = 1000, LocalComparablePrice = 6 }
    };
    private static PurchaseEvidenceSnapshot Evidence(PurchaseSalesSample? own = null) => new(own,
        null, new(0,null,null,null,0,null,null));
    private static FirstPurchaseAssessment Evaluate(PurchaseForm quote, PurchaseEvidenceSnapshot? evidence = null) =>
        PurchaseDecisionEngine.Evaluate(quote, Today, "Whole store", null, null, null, evidence ?? Evidence());

    [Fact] public void StoreInventoryNeverChangesPurchaseDecisionOrQuantity()
    {
        var quote = Quote(100);
        quote.ComparableProduct = "Similar item";
        quote.ComparableUnitsSold30Days = 60;
        quote.Planning.BuyingBudget = 3000;
        var withoutStock = Evaluate(quote, Evidence());
        var withStock = Evaluate(quote, Evidence() with
            { SimilarStock = 200, CategoryStock = 1102, EquivalentStock = 200, CategoryDelivered90 = 0 });
        Assert.Equal(PurchaseVerdict.Buy, withoutStock.Details!.Snapshot!.Verdict);
        Assert.Equal(withoutStock.Details.Snapshot.Verdict, withStock.Details!.Snapshot!.Verdict);
        Assert.Equal(withoutStock.SuggestedUnits, withStock.SuggestedUnits);
        Assert.Equal(withoutStock.Details.Snapshot.Trace, withStock.Details.Snapshot.Trace);
        Assert.DoesNotContain(withStock.Details.Snapshot.Trace, rule => rule.Rule == "EXISTING_STOCK");
    }

    [Fact] public void ConfirmedCustomersSupportAnAffordableProfitableOrderWithoutSalesHistory()
    {
        var q=Quote(); q.ConfirmedCustomerUnits=10;
        var result=Evaluate(q);
        Assert.Equal(FirstPurchaseOutcome.Pilot,result.Outcome); Assert.Equal(10,result.SuggestedUnits);
    }
    [Fact] public void ComparableProductSalesDoNotEraseConfirmedCustomerRequests()
    {
        var q=Quote(50);q.ConfirmedCustomerUnits=100;
        var result=Evaluate(q,Evidence(new(60,30,90,30,1)));
        Assert.NotEqual(FirstPurchaseOutcome.UseExistingStock,result.Outcome);
        Assert.True(result.SuggestedUnits>0);
    }
    [Fact] public void ProductSpecificDemandDrivesTheRecommendation()
    {
        var q=Quote(50);q.ConfirmedCustomerUnits=25;q.ComparableProduct="Similar item";q.ComparableUnitsSold30Days=30;
        var result=Evaluate(q,Evidence());
        Assert.NotEqual(FirstPurchaseOutcome.UseExistingStock,result.Outcome);
        Assert.True(result.SuggestedUnits>0);
        Assert.DoesNotContain("1,114",PurchasePresentation.Reason(result,false));
    }
    [Fact] public void LowHistoricalPaceMustNotOverrideExplicitConfirmedRequests()
    {
        var q=Quote(100);q.ConfirmedCustomerUnits=100;q.Planning.BuyingBudget=10000;
        Assert.Equal(100,Evaluate(q,Evidence(new(50,1,90,1,1))).SuggestedUnits);
    }
    [Fact] public void AOneUnitTrialMustNotBeReducedToZero()
    {
        var q=Quote(1);q.ComparableUnitsSold30Days=10;q.ComparableProduct="Similar item";
        var result=Evaluate(q);Assert.Equal(FirstPurchaseOutcome.Proceed,result.Outcome);Assert.Equal(1,result.SuggestedUnits);
    }
    [Fact] public void StableRecordedSalesDoNotRequireArbitraryTenPercentGrowth()
    {
        var q=Quote();Assert.Equal(FirstPurchaseOutcome.Proceed,Evaluate(q,Evidence(new(90,30,90,30,1))).Outcome);
    }
    [Fact] public void MissingDemandIsUncertaintyRatherThanEvidenceOfLoss()
    {
        Assert.Equal(FirstPurchaseOutcome.ValidateDemand,Evaluate(Quote()).Outcome);
    }
    [Fact] public void LosingOrderIsRejectedEvenWhenCustomersAreConfirmed()
    {
        var q=Quote();q.ConfirmedCustomerUnits=10;q.Planning.InboundTotal=200;
        var r=Evaluate(q);Assert.Equal(FirstPurchaseOutcome.AvoidOrder,r.Outcome);
        Assert.Equal(-17,r.Details!.Economics.NetPerUnit);
        Assert.Equal("-283.3%", PurchasePresentation.Percent(r.Details.Economics.MarginPercent));
    }
    [Fact] public void ZeroBudgetCannotFundAConfirmedOrder()
    {
        var q=Quote();q.ConfirmedCustomerUnits=10;q.Planning.BuyingBudget=0;
        Assert.Equal(FirstPurchaseOutcome.HoldCapital,Evaluate(q).Outcome);
    }
    [Fact] public void MissingBudgetIsNotReportedAsZeroBudget()
    {
        var q=Quote();q.ConfirmedCustomerUnits=10;q.Planning.BuyingBudget=null;
        var r=Evaluate(q);Assert.Equal(FirstPurchaseOutcome.Proceed,r.Outcome);Assert.Null(r.Details!.Economics.CapitalSharePercent);
    }
    [Fact] public void BudgetCapsEvenConfirmedQuantities()
    {
        var q=Quote(100);q.ConfirmedCustomerUnits=100;q.Planning.BuyingBudget=120;
        Assert.InRange(Evaluate(q).SuggestedUnits!.Value,1,10);
    }
    [Fact] public void LateArrivalIsDistinctFromAnUnprofitableOrder()
    {
        var q=Quote();q.ConfirmedCustomerUnits=10;q.NeededBy=Today.AddDays(2);
        var r=Evaluate(q);Assert.Equal(FirstPurchaseOutcome.HoldTiming,r.Outcome);
        Assert.NotEqual("Do not buy now",r.Decision);
    }
    [Fact] public void OnlineCostsIncludeCommissionShippingAndReturns()
    {
        var q=Quote();q.Planning.Channel=PurchaseChannel.StockMind;q.Planning.InboundTotal=10;
        q.Planning.DeliveryPerUnit=1;q.Planning.ReturnRatePercent=10;
        var r=Evaluate(q);var x=r.Details!.Economics;
        Assert.Equal(1.8m,x.PlatformFeePerUnit);Assert.Equal(.6m,x.ReturnReservePerUnit);
        Assert.Equal(4,x.LandedUnitCost);Assert.Equal(-1.4m,x.NetPerUnit);
    }
    [Fact] public void InboundFreightIsOneShipmentTotalAndAllocatedAcrossPlannedUnits()
    {
        var q=Quote(100);q.ConfirmedCustomerUnits=100;q.Planning.InboundTotal=20;q.Planning.BuyingBudget=10000;
        var economics=Evaluate(q).Details!.Economics;
        Assert.Equal(20,economics.InboundShipmentCost);
        Assert.Equal(.20m,economics.InboundPerUnit);
        Assert.Equal(3.20m,economics.LandedUnitCost);
        Assert.Equal(320,economics.UpfrontOrderCost);
        Assert.Equal(2.80m,economics.NetPerUnit);
        Assert.Equal("46.7%", PurchasePresentation.Percent(economics.MarginPercent));
    }
}
