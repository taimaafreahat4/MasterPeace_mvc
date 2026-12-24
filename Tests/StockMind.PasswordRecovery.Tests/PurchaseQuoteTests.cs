using StockMind.Models;
using StockMind.Models.Database;
using StockMind.Services;
using Xunit;

namespace StockMind.PasswordRecovery.Tests;

public sealed class PurchaseQuoteTests
{
    private static readonly DateOnly Today = new(2026, 12, 23);
    private static readonly PurchaseEvidenceSnapshot Empty = new(null,
        "Irbid", new(0, null, null, null, 0, null, null));

    [Fact]
    public void GoldenQuoteUsesExactTotalsAndIgnoresCategoryInventory()
    {
        var quote = Golden();
        var result = Evaluate(quote, Empty);
        var details = result.Details!;
        var snapshot = details.Snapshot!;
        var totals = snapshot.Totals;
        Assert.Equal(PurchaseVerdict.TrialOrder, snapshot.Verdict);
        Assert.Equal(PurchaseReason.SlowOrder, snapshot.Reason);
        Assert.Equal(1722.72m, totals.SupplierSubtotal);
        Assert.Equal(1762.36m, totals.Economics.UpfrontOrderCost);
        Assert.Equal(2664m, totals.Revenue);
        Assert.Equal(.30m, totals.Economics.ReturnReservePerUnit);
        Assert.Equal(133.20m, totals.TotalReturnReserve);
        Assert.Equal(768.44m, totals.FullProfit);
        Assert.Equal(768.44m / 2664m * 100, totals.Economics.MarginPercent);
        Assert.Equal("28.8%", PurchasePresentation.Percent(totals.Economics.MarginPercent));
        Assert.Equal("JOD 1.73", PurchasePresentation.Money(totals.Economics.NetPerUnit, false));
        Assert.Equal(310m, totals.BreakEven);
        Assert.Equal(10m / 30, details.DailyPace);
        Assert.Equal(1323m, Math.Round(details.PlannedSaleDays!.Value));
        Assert.Equal(new decimal[] { -1129.66m, -496.96m, 135.74m, 768.44m }, totals.SellThrough.Select(row => row.NetCash));
        Assert.Equal(new DateOnly(2026, 12, 31), snapshot.CustomerArrival);
        Assert.Equal(new DateOnly(2027, 3, 1), result.Fit!.SeasonStarts);
        Assert.Equal(new DateOnly(2027, 5, 31), result.Fit.SeasonEnds);
        Assert.Contains("beyond the 92-day selling window", PurchasePresentation.Reason(result, false));
        Assert.DoesNotContain("914", PurchasePresentation.Reason(result, false));
        Assert.Equal(117.24m, snapshot.RecommendedCost);
        Assert.Equal(7, details.Reasons.Count);
    }

    [Fact]
    public void SavedReportAndPdfConsumeTheSameUnroundedQuoteAsThePreview()
    {
        var q = Golden();
        var preview = PurchaseQuoteCalculator.Calculate(q);
        var snapshot = Evaluate(q, Empty);
        var json = System.Text.Json.JsonSerializer.Serialize(new PurchaseScenario(null, null, null, null, 0)
            { FirstPurchase = snapshot, SupplierLeadTimeDays = q.SupplierLeadTimeDays });
        var scenario = PurchaseScenario.Read(json);
        var row = new AdvisorAnalysis { ProductName = q.ProductName, PurchaseQuantity = q.Quantity,
            PurchaseUnitCost = q.UnitCost, ExpectedSellingPrice = q.SellingPrice };
        var report = new PurchaseAnalysisReport(row, scenario);
        Assert.Equal(preview.FullProfit, report.FullProfit);
        Assert.Equal(preview.BreakEven, report.BreakEven);
        Assert.Equal(preview.Economics.MarginPercent, report.Margin);
        var presentation = new PurchasePresentation(report, false);
        Assert.Contains(presentation.MoneyRows(), r => r.Value == "JOD 768.44");
        Assert.DoesNotContain(presentation.EvidenceSections().SelectMany(section => section.Rows),
            row => row.Label.Contains("inventory", StringComparison.OrdinalIgnoreCase));
        var pdf = new PurchaseAnalysisPdfService();
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
        foreach (var arabic in new[] { false, true })
            Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(pdf.Create(row, scenario, "Test seller", arabic)[..4]));
    }

    [Fact]
    public void OlderInventoryBasedSavedReportsAreMarkedForRefresh()
    {
        var quote = Golden();
        var current = Evaluate(quote, Empty);
        var oldDetails = current.Details! with
        {
            Snapshot = current.Details.Snapshot! with
            {
                EngineVersion = PurchaseDecisionEngine.EngineVersion - 1,
                Verdict = PurchaseVerdict.DoNotBuy,
                Reason = PurchaseReason.ExistingStock
            }
        };
        var oldAssessment = current with { Details = oldDetails };
        var row = new AdvisorAnalysis { ProductName = quote.ProductName, PurchaseQuantity = quote.Quantity,
            PurchaseUnitCost = quote.UnitCost, ExpectedSellingPrice = quote.SellingPrice };
        var report = new PurchaseAnalysisReport(row,
            new PurchaseScenario(null, null, null, null, 0) { FirstPurchase = oldAssessment });
        var presentation = new PurchasePresentation(report, false);
        Assert.True(report.NeedsRefresh);
        Assert.Contains("older rules", presentation.PrimaryReason);
        Assert.DoesNotContain("914", presentation.PrimaryReason);
    }

    [Fact]
    public void TrialUsesExactFreightAndBuyingBudget()
    {
        var quote = Simple();
        quote.Quantity = 100;
        quote.Planning.InboundTotal = 80m;
        quote.Planning.BuyingBudget = 1000m;
        var evidence = Empty with { Equivalent = new(90, 30, 300, 100, 1) };
        var result = Evaluate(quote, evidence).Details!.Snapshot!;
        Assert.Equal(PurchaseVerdict.TrialOrder, result.Verdict);
        Assert.Equal(56, result.RecommendedUnits);
        Assert.Equal(248m, result.RecommendedCost);
        quote.Planning.BuyingBudget = 100;
        Assert.Equal(PurchaseVerdict.DoNotBuy, Evaluate(quote, evidence).Details!.Snapshot!.Verdict);
    }

    [Fact]
    public void HealthyOrderCanWaitUntilCloserToTheSeason()
    {
        var quote = Simple();
        quote.TargetSellingSeason = PurchaseSeason.Spring;
        var evidence = Empty with { Equivalent = new(90, 30, 90, 30, 1) };
        var result = Evaluate(quote, evidence).Details!.Snapshot!;
        Assert.Equal(PurchaseVerdict.Wait, result.Verdict);
        Assert.Equal(new DateOnly(2027, 2, 15), result.OrderLaterOn);
        var inSeason = Evaluate(quote, evidence, new(2027, 4, 1));
        Assert.Equal(PurchaseVerdict.Buy, inSeason.Details!.Snapshot!.Verdict);
        Assert.Equal(new DateOnly(2027, 3, 1), inSeason.Fit!.SeasonStarts);
    }

    [Fact]
    public void ValidationAndDiscountUseTheEnteredOrderQuantity()
    {
        var quote = Simple();
        quote.Quantity = 9;
        quote.Planning.QuantityDiscountPercent = 3;
        quote.NeededBy = Today;
        quote.ConfirmedCustomerUnits = 11;
        quote.ComparableProduct = "10";
        var errors = PurchaseQuoteValidation.Check(quote, Today).Select(e => e.Field).ToArray();
        Assert.Equal(new[] { "ConfirmedCustomerUnits", "ComparableProduct", "NeededBy" }, errors);
        Assert.True(PurchaseQuoteCalculator.CanPreview(quote));
        Assert.Equal(26.19m, PurchaseQuoteCalculator.Calculate(quote).SupplierSubtotal);
        quote.Quantity = 10;
        Assert.Equal(29.10m, PurchaseQuoteCalculator.Calculate(quote).SupplierSubtotal);
    }

    [Fact]
    public void ZeroObservedPaceLeavesDurationUnknown()
    {
        var quote = Simple();
        quote.ComparableProduct = "Comparison";
        quote.ComparableUnitsSold30Days = 0;
        quote.VisitorsPerDay = 56;
        var details = Evaluate(quote, Empty).Details!;
        Assert.Equal(0, details.DailyPace);
        Assert.Null(details.PlannedSaleDays);
        Assert.True(details.Snapshot!.PaceConflict);
    }

    private static FirstPurchaseAssessment Evaluate(PurchaseForm q, PurchaseEvidenceSnapshot e, DateOnly? today = null)
        => PurchaseDecisionEngine.Evaluate(q, today ?? Today, "Irbid", null, null, null, e);

    private static PurchaseForm Simple() => new()
    {
        ProductName = "Sample", Quantity = 10, UnitCost = 3, SellingPrice = 6, SupplierLeadTimeDays = 7,
        Planning = new() { Channel = PurchaseChannel.InStore, InboundTotal = 0, ReturnRatePercent = 0 }
    };

    internal static PurchaseForm Golden() => new()
    {
        ProductName = "accesories", Quantity = 444, UnitCost = 4, SellingPrice = 6,
        SupplierLeadTimeDays = 8, NeededBy = new(2027, 3, 4), TargetSellingSeason = PurchaseSeason.Spring,
        ConfirmedCustomerUnits = 3, ComparableProduct = "Similar item", ComparableUnitsSold30Days = 10, VisitorsPerDay = 56,
        Planning = new()
        {
            Channel = PurchaseChannel.InStore, InboundTotal = 20, CustomsTotal = 10, TaxesTotal = 5,
            PackagingTotal = 4.64m, ReturnRatePercent = 5, QuantityDiscountPercent = 3
        }
    };
}
