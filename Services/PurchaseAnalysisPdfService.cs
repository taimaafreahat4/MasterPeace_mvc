using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using StockMind.Models;
using StockMind.Models.Database;

namespace StockMind.Services;

public sealed class PurchaseAnalysisPdfService
{
    private const string Ink = "#141E3D";
    private const string Muted = "#536381";
    private const string Purple = "#6134CB";
    private const string Border = "#E5DFF1";
    private const string Tint = "#F7F4FF";
    private const string Positive = "#167657";
    private const string Negative = "#A22C48";
    private static readonly Lazy<byte[]> BrandWordmark = new(() => File.ReadAllBytes(
        Path.Combine(AppContext.BaseDirectory, "App_Data", "Branding", "stockmind-wordmark.png")));
    private static readonly Lazy<bool> ArabicFontReady = new(() =>
    {
        using var stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "App_Data", "Fonts", "NotoNaskhArabic-Regular.ttf"));
        QuestPDF.Drawing.FontManager.RegisterFontFromStream(stream);
        return true;
    });

    public byte[] Create(AdvisorAnalysis analysis, PurchaseScenario? scenario, string storeName, bool arabic = false)
    {
        var report = new PurchaseAnalysisReport(analysis, scenario);
        if (report.Snapshot is not null) return CreateQuote(report, storeName, arabic);

        return Document.Create(document => document.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.MarginHorizontal(36);
            page.MarginVertical(26);
            page.DefaultTextStyle(style => style.FontFamily("Lato").FontSize(9.5f).FontColor(Ink));
            page.Header().PaddingBottom(11).BorderBottom(1).BorderColor(Border).Row(row =>
            {
                row.ConstantItem(150).Height(31).AlignMiddle().Image(BrandWordmark.Value).FitWidth();
                row.RelativeItem().PaddingLeft(10).Column(column =>
                {
                    column.Item().Text(Empty(storeName, "Seller workspace")).FontColor(Muted);
                });
                row.AutoItem().AlignRight().Column(column =>
                {
                    column.Item().Text($"Purchase analysis #{analysis.AnalysisId}").Bold();
                    var utc = DateTime.SpecifyKind(analysis.CreatedAt, DateTimeKind.Utc);
                    column.Item().Text(utc.ToString("dd MMM yyyy, HH:mm 'UTC'")).FontSize(8).FontColor(Muted);
                });
            });
            page.Content().PaddingTop(14).Column(column =>
            {
                column.Spacing(12);
                column.Item().Column(title =>
                {
                    title.Item().Text(report.FirstPurchase is null ? "Should I buy this quantity?" : "Should I buy this new product?").FontSize(24).Bold();
                    title.Item().PaddingTop(3).Text(analysis.ProductName).FontSize(13).FontColor(Muted);
                });
                if (report.UsesSimulatedSales)
                    column.Item().Background(Tint).Padding(8).Text("Sales data note. The preloaded sales for this product are simulated.").FontColor(Muted);
                column.Item().Element(container => Decision(container, report));
                if (report.Details is null && report.Fit is { } fit)
                    column.Item().Element(container => Fit(container, fit, report));
                column.Item().Row(row =>
                {
                    row.Spacing(10);
                    row.RelativeItem().Element(container => Panel(container, "Purchase details", details =>
                    {
                        Detail(details, "Category", Empty(analysis.Category?.CategoryName));
                        if (report.Fit is null) Detail(details, "Location", Empty(analysis.StoreLocation));
                        Detail(details, "Planned quantity", Units(report.Quantity));
                        Detail(details, "Cost per unit", Money(report.Cost));
                        Detail(details, "Expected selling price", Money(report.Price));
                        Detail(details, "Supplier lead time", scenario?.SupplierLeadTimeDays > 0 ? $"{scenario.SupplierLeadTimeDays} days" : "Unavailable");
                    }));
                    row.RelativeItem().Element(container => Panel(container, "Order costs and profit", details =>
                    {
                        Detail(details, "Full order cost", Money(report.Investment));
                        if (report.Details is { } economics)
                        {
                            Detail(details, "Inbound shipping for the full shipment", Money(economics.Economics.InboundShipmentCost));
                            Detail(details, "Shipping allocated per unit", Money(economics.Economics.InboundPerUnit));
                            Detail(details, $"Platform fee per unit ({economics.Economics.PlatformRatePercent:N0}%)", Money(economics.Economics.PlatformFeePerUnit));
                            Detail(details, "Seller delivery per unit", Money(economics.Economics.DeliveryPerUnit));
                            Detail(details, "Amount set aside for returns per item", Money(economics.Economics.ReturnReservePerUnit));
                        }
                        Detail(details, report.Details is null ? "Gross profit per unit" : "Estimated net profit per unit", Money(report.ProfitPerUnit));
                        Detail(details, report.Details is null ? "Gross margin" : "Profit after costs (%)",
                            report.Margin is decimal margin ? $"{margin:N2}%" : "Unavailable");
                        Detail(details, "Revenue if all sell", Money(report.Revenue));
                        Detail(details, report.Details is null ? "Gross profit if all sell" : "Estimated net profit if all sell",
                            Money(report.FullProfit), report.FullProfit is < 0 ? Negative : Positive);
                        Detail(details, "Units to recover cost", report.BreakEven is decimal units ? $"{units:N0}" : "Unavailable");
                    }));
                });
                column.Item().Text(report.Details is null
                    ? "Financial estimates exclude shipping, fees, taxes, discounts and returns."
                    : "Estimates use the entered operating costs, platform commission and a reserve for refunds. Add other applicable costs to the quote inputs.")
                    .FontSize(8).FontColor(Muted);
                if (report.Details is not null)
                    column.Item().Background(Tint).Padding(10).Text(PurchaseDecisionDetails.Disclaimer).FontColor(Purple);
                if (report.Fit is null)
                {
                    if (report.FirstPurchase is { } firstPurchase)
                        column.Item().Element(container => DemandContext(container, firstPurchase, scenario));
                    else
                    column.Item().Row(row =>
                    {
                        row.Spacing(10);
                        row.RelativeItem().Element(container => Panel(container, "Sales in the last 30 days", details => Sales(details, report)));
                        row.RelativeItem().Element(container => Panel(container, "Stock and demand", details => Stock(details, report)));
                    });
                }

                column.Item().PageBreak();

                if (report.Details is { } decision && report.Fit is { } enrichedFit)
                {
                    column.Item().Text("What we checked").FontSize(22).Bold();
                    column.Item().Element(container => Fit(container, enrichedFit, report));
                    column.Item().Element(container => Panel(container, "Sources used", details =>
                    {
                        details.Item().Text(PurchaseReportCopy.SalesSource(decision)).Bold();
                        if (decision.EvidenceOrders is int count)
                            Detail(details, "Delivered orders counted in 90 days", count.ToString("N0"));
                        if (decision.Evidence.Equivalent is { } own)
                            Detail(details, "Equivalent deliveries, 30 / 90 days", $"{own.Units30:N0} / {own.Units90:N0}");
                        Detail(details, "Matching marketplace sellers", decision.Evidence.Market.Sellers.ToString("N0"));
                        Detail(details, "Comparable price used", Money(decision.MarketPrice));
                        if (decision.Evidence.Market.CheaperLot is { } lot)
                            details.Item().Text($"Listed surplus lot #{lot.ListingId}: {lot.LotUnits:N0} units at {Money(lot.UnitPrice)} each before delivery.").FontColor(Muted);
                    }));
                    column.Item().PageBreak();
                }

                column.Item().Text("Sales and next steps").FontSize(22).Bold();
                if (report.FirstPurchase is { Fit: not null } newPurchase)
                    column.Item().Element(container => DemandContext(container, newPurchase, scenario));
                column.Item().Element(container => Panel(container, "What if only part of the order sells?", details =>
                {
                    details.Item().Text("Cash after the full purchase cost. Unsold units stay in stock.").FontSize(8.5f).FontColor(Muted);
                    var cashChart = PurchaseAnalysisCharts.CashRecovery(report);
                    details.Item().Row(row =>
                    {
                        row.Spacing(10);
                        if (cashChart.Length > 0)
                        {
                            row.RelativeItem().Column(chart =>
                            {
                                chart.Item().Svg(cashChart).FitWidth();
                                if (report.BreakEven <= report.Quantity)
                                    chart.Item().Text($"Green marker · recover cost at {report.BreakEven:N0} units").FontSize(8).FontColor(Positive);
                                if (report.CommittedToNewProduct is > 0)
                                    chart.Item().Text($"Purple marker · commitments for {report.CommittedToNewProduct:N0} units").FontSize(8).FontColor(Purple);
                            });
                        }
                        row.RelativeItem(1.35f).Column(table => Scenarios(table, report));
                    });
                    if (report.ProceedsPerSale <= 0 || report.BreakEven > report.Quantity)
                        details.Item().PaddingTop(4).Text("Selling the entire order at the entered price would leave part of the purchase cost unrecovered.").FontColor(Negative);
                    else if (report.BreakEvenMonths is decimal months && report.BreakEven is decimal units)
                        details.Item().PaddingTop(4).Text($"Recent sales suggest about {months:0.#} months to sell the {units:N0} units needed to recover cost.").FontColor(Muted);
                    else if (report.CommittedToNewProduct is int committed && report.BreakEven is decimal recovery && recovery > committed)
                        details.Item().PaddingTop(4).Text($"The full order needs {recovery - committed:N0} more sales to recover its cost if all entered commitments become sales.").FontColor(Muted);
                }));
                column.Item().Element(container => Panel(container, "What to do next", details =>
                {
                    details.Item().Text(report.Details is { } detailsUsed ? PurchaseReportCopy.SalesSource(detailsUsed) : report.Evidence);
                    AddParagraph(details, report.Explanation);
                    if (report.Explanation != report.FinancialAssessment) AddParagraph(details, report.FinancialAssessment);
                    if (report.Risks.Count > 0 && report.Fit is null) List(details, "Risks to check", report.Risks);
                    if (report.NextSteps.Count > 0) List(details, "Recommended next steps", report.NextSteps);
                    if (report.FirstPurchase is null)
                    {
                        if (scenario?.CategoryUnitsSoldLast90Days is int sold) Detail(details, "Category units sold in 90 days", $"{sold:N0}");
                        if (scenario?.CategoryStockOnHand is int onHand) Detail(details, "Category units on hand", $"{onHand:N0}");
                    }
                    if (scenario?.StoreVisitorsPerDay is int visitors) Detail(details, "Average daily visitors", $"{visitors:N0}");
                }));
                if (report.FollowThrough is { } outcome)
                    column.Item().Element(container => Panel(container, "Seller-reported outcome", details =>
                    {
                        Detail(details, "Status", outcome.Status);
                        Detail(details, "Bought / sold", $"{outcome.BoughtUnits:N0} / {outcome.SoldUnits:N0}");
                        Detail(details, "Recorded on", outcome.ObservedOn.ToString("dd MMM yyyy"));
                    }));
            });
            page.Footer().PaddingTop(7).BorderTop(1).BorderColor(Border).Row(row =>
            {
                row.RelativeItem().Text("StockMind  /  Private seller report").FontSize(8).FontColor(Muted);
                row.AutoItem().Text(text =>
                {
                    text.Span("Page ");
                    text.CurrentPageNumber();
                    text.Span(" of ");
                    text.TotalPages();
                });
            });
        })).GeneratePdf();
    }

    private static byte[] CreateQuote(PurchaseAnalysisReport report, string storeName, bool arabic)
    {
        var copy = new PurchasePresentation(report, arabic);
        _ = ArabicFontReady.Value;
        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(32);
            if (arabic) page.ContentFromRightToLeft();
            page.DefaultTextStyle(style => (arabic ? style.FontFamily("Noto Naskh Arabic", "Lato") : style.FontFamily("Lato", "Noto Naskh Arabic"))
                .FontSize(10).FontColor(Ink));
            page.Header().BorderBottom(1).BorderColor(Border).PaddingBottom(8).Row(row =>
            {
                row.RelativeItem().Text("StockMind").Bold().FontColor(Purple);
                row.RelativeItem().Text(storeName);
            });
            page.Content().PaddingVertical(12).Column(column =>
            {
                column.Spacing(12);
                column.Item().Text(report.Analysis.ProductName).FontSize(23).Bold();
                Rows(copy.T("Supplier quote", "عرض المورّد"), copy.QuoteRows());
                column.Item().Background(Tint).Padding(10).Column(recommendation =>
                {
                    recommendation.Spacing(5);
                    recommendation.Item().Text(copy.Verdict).FontSize(18).Bold().FontColor(Purple);
                    recommendation.Item().Text(copy.PrimaryReason);
                    if (copy.Snapshot.RecommendedUnits > 0)
                        recommendation.Item().Text($"{PurchasePresentation.Number(copy.Snapshot.RecommendedUnits)} {copy.T("units", "قطعة")} · {copy.Currency(copy.Snapshot.RecommendedCost)}").Bold();
                    else if (copy.Snapshot.Verdict == PurchaseVerdict.Wait)
                        recommendation.Item().Text($"{copy.T("Order by", "اطلبي بحلول")} {copy.Day(copy.Snapshot.OrderLaterOn)}").Bold();
                    foreach (var line in copy.SupportingReasons().Take(3)) recommendation.Item().Text(line);
                });
                Rows(copy.T("Key figures", "الأرقام الرئيسية"), copy.Metrics().Select(row =>
                    (row.Label, row.Note is null ? row.Value : $"{row.Value} · {row.Note}")));
                Rows(copy.T("Before you buy", "قبل الشراء"), copy.Checks().Select(row => ($"{row.Label} · {copy.Status(row.Level)}", row.Detail)));
                Rows(copy.T("Where the money goes", "تفاصيل تكاليف الطلب"), copy.MoneyRows());
                Rows(copy.T("What if only part of the order sells?", "ماذا لو بعتِ جزءًا من الطلب فقط؟"),
                    new[] { (copy.T("Units to recover cost", "قطع لاسترداد التكلفة"), copy.BreakEven) }
                        .Concat(report.SellThrough.Select(row => ($"{row.Percent}% · {PurchasePresentation.Number(row.Sold)} {copy.T("sold", "قطعة مباعة")}", copy.Currency(row.NetCash)))));
                foreach (var evidence in copy.EvidenceSections())
                    Rows(evidence.Heading, evidence.Rows);
                if (copy.AiExplanation is { } explanation)
                    Rows(copy.T("Explanation written with AI", "شرح صيغ بالذكاء الاصطناعي"), [(string.Empty, explanation)]);
                Rows(copy.T("Next steps", "الخطوات التالية"), copy.NextSteps().Select(line => (string.Empty, line)));
                if (report.FollowThrough is { } actual)
                    Rows(copy.T("Actual outcome", "النتيجة الفعلية"),
                        [(copy.T("Units bought", "القطع المشتراة"), PurchasePresentation.Number(actual.BoughtUnits)),
                         (copy.T("Units sold", "القطع المباعة"), PurchasePresentation.Number(actual.SoldUnits)),
                         (copy.T("Date bought", "تاريخ الشراء"), copy.Day(actual.PurchasedOn))]);

                void Rows(string title, IEnumerable<(string Label, string Value)> rows) =>
                    column.Item().Element(container => Panel(container, title, details =>
                    {
                        foreach (var row in rows)
                        {
                            if (string.IsNullOrEmpty(row.Label)) details.Item().Text(row.Value);
                            else Detail(details, row.Label, row.Value);
                        }
                    }));
            });
            page.Footer().AlignCenter().Text(text =>
            {
                text.Span($"{copy.T("Analysis", "التحليل")} #{report.Analysis.AnalysisId} · ");
                text.CurrentPageNumber();
            });
        })).GeneratePdf();
    }

    private static void Decision(IContainer container, PurchaseAnalysisReport report)
    {
        container.Background(Tint).Border(1).BorderColor(Border).Padding(13).Row(row =>
        {
            row.Spacing(12);
            row.RelativeItem(1.2f).Column(column =>
            {
                column.Item().Text("PURCHASE RECOMMENDATION").FontSize(8).Bold().FontColor(Purple);
                column.Item().PaddingTop(4).Text(report.Decision).FontSize(17).Bold();
                if (PurchaseReportCopy.DecisionReason(report) is { } reason)
                    column.Item().PaddingTop(4).Text(reason).FontSize(8.5f).FontColor(Muted);
                var signals = new List<string>();
                if (report.Details is { } details)
                    signals.Add($"{PurchaseReportCopy.Confidence(details.Confidence)} · {details.Inputs.ChannelLabel}");
                if (report.FirstPurchase is null && report.Analysis.RiskScore is decimal risk) signals.Add($"AI risk score {Math.Clamp(risk, 0, 100):N0}/100");
                if (report.FirstPurchase is null && report.Scenario?.Confidence is int confidence) signals.Add($"Model confidence {Math.Clamp(confidence, 0, 100)}%");
                if (signals.Count > 0) column.Item().PaddingTop(4).Text(string.Join("  /  ", signals)).FontSize(8).FontColor(Muted);
            });
            row.RelativeItem().Column(column =>
            {
                column.Item().Text("HOW MANY TO BUY").FontSize(8).Bold().FontColor(Purple);
                column.Item().PaddingTop(4).Text(report.SuggestedQuantity is int units ? $"{units:N0} units" : "Insufficient evidence").FontSize(15).Bold();
                if (report.SuggestedInvestment.HasValue)
                    column.Item().PaddingTop(4).Text($"Order cost {Money(report.SuggestedInvestment)}").FontColor(Muted);
                if (report.Details?.SuggestedSaleDays is decimal days && days > 0)
                    column.Item().PaddingTop(3).Text($"Approximate selling time {days:N0} days").FontColor(Muted);
            });
        });
    }

    private static void Fit(IContainer container, PurchaseFit fit, PurchaseAnalysisReport report)
    {
        Panel(container, "Before you buy", details =>
        {
            details.Item().Text(fit.Location).Bold().FontColor(Purple);
            details.Item().Row(row =>
            {
                row.Spacing(12);
                row.RelativeItem().Column(chart =>
                {
                    chart.Item().Svg(PurchaseAnalysisCharts.Radar(fit)).FitWidth();
                    chart.Item().Text("Green means good. Yellow means check this. Red means not good. A missing dot means we need more info.")
                        .FontSize(8).FontColor(Muted);
                });
                row.RelativeItem(1.45f).Column(factors =>
                {
                    factors.Spacing(3);
                    foreach (var factor in PurchaseReportCopy.Checks(report))
                    {
                        factors.Item().Text($"{factor.Label} · {PurchaseReportCopy.Status(factor.Level)}").FontSize(8.5f).Bold();
                        factors.Item().Text(factor.Detail).FontSize(7.8f).FontColor(Muted);
                    }
                });
            });
            details.Item().Text($"Estimated arrival {fit.ArrivesOn:dd MMM yyyy}  |  Needed by {fit.NeededBy?.ToString("dd MMM yyyy") ?? "Not entered"}  |  {fit.SeasonLabel}")
                .FontSize(8).Bold().FontColor(Muted);
            if (fit.SeasonStarts is DateOnly start && fit.SeasonEnds is DateOnly end)
                details.Item().Text($"Selling dates {start:dd MMM yyyy} – {end:dd MMM yyyy}").FontSize(8).FontColor(Muted);
            if (fit.MapPoint is { } point)
                details.Item().Hyperlink(point.GoogleMapsUrl).Text($"Branch map pin {point.Coordinates} · Open Google Maps")
                    .FontSize(8).FontColor(Purple);
            else if (fit.RecordedAddress is { } address)
                details.Item().Hyperlink(PurchaseMapPoint.SearchUrl(address)).Text("Search recorded branch address on Google Maps")
                    .FontSize(8).FontColor(Purple);
        });
    }

    private static void DemandContext(IContainer container, FirstPurchaseAssessment assessment, PurchaseScenario? scenario)
    {
        container.Row(row =>
        {
            row.Spacing(10);
            row.RelativeItem().Element(panel => Panel(panel, "What you entered about sales", details =>
            {
                Detail(details, "Confirmed customer units", Units(assessment.ConfirmedCustomerUnits));
                Detail(details, "Comparable product", Empty(assessment.ComparableProduct));
                Detail(details, "Comparable sales in 30 days", Units(assessment.ComparableUnitsSold30Days));
            }));
            row.RelativeItem().Element(panel => Panel(panel, "What this recommendation uses", details =>
            {
                if (assessment.Fit?.Substitute is { } substitute)
                {
                    Detail(details, "Selected comparable product", substitute.Name);
                    Detail(details, "Comparable product sales in 30 days", Units(substitute.DeliveredLast30Days));
                }
                Detail(details, "Current store inventory", "Not used in this recommendation.");
            }));
        });
    }

    private static void Panel(IContainer container, string heading, Action<ColumnDescriptor> contents)
    {
        container.Border(1).BorderColor(Border).Background(Colors.White).Padding(11).Column(column =>
        {
            column.Spacing(5);
            column.Item().Text(heading).FontSize(12).Bold().FontColor(Ink);
            contents(column);
        });
    }

    private static void Detail(ColumnDescriptor column, string label, string value, string color = Ink)
    {
        column.Item().BorderBottom(.5f).BorderColor(Border).PaddingVertical(3).Row(row =>
        {
            row.Spacing(6);
            row.RelativeItem(1.15f).Text(label).FontSize(8.3f).FontColor(Muted);
            row.RelativeItem().AlignRight().Text(value).FontSize(8.3f).Bold().FontColor(color);
        });
    }

    private static void Sales(ColumnDescriptor column, PurchaseAnalysisReport report)
    {
        var history = report.SalesHistory;
        if (history.Count == 0)
        {
            column.Item().Text("This saved analysis has no delivered-sales series for the selected product and location.").FontColor(Muted);
            return;
        }
        column.Item().Text($"{Units(report.MonthlySales)} delivered. Dates mark the start of each period.").FontSize(8.2f).FontColor(Muted);
        var max = history.Select(period => period.DeliveredUnits).Append(1).Max();
        foreach (var period in history)
            Bar(column, period.Label, period.DeliveredUnits.ToString("N0"), (decimal)period.DeliveredUnits / max, Purple);
    }

    private static void Stock(ColumnDescriptor column, PurchaseAnalysisReport report)
    {
        if (report.Forecast is not { } forecast)
        {
            column.Item().Text("This saved report has no product-level stock and sales data.").FontColor(Muted);
            return;
        }
        column.Item().Text(forecast.ScopeName).FontSize(8.2f).FontColor(Muted);
        Detail(column, "Free stock", Units(report.FreeStock));
        Detail(column, "Incoming stock", Units(forecast.Incoming));
        Detail(column, "Free stock after order", Units(report.StockAfterOrder));
        Detail(column, $"{forecast.HorizonDays}-day demand", Units(forecast.ForecastMidpoint));
        if (report.Scenario?.DemandDuringLeadTime is int lead) Detail(column, "Demand during lead time", Units(lead));
    }

    private static void Scenarios(ColumnDescriptor column, PurchaseAnalysisReport report)
    {
        var scenarios = report.SellThrough;
        if (scenarios.Count == 0)
        {
            column.Item().Text("Order quantity, cost and selling price are required for these calculations.").FontColor(Muted);
            return;
        }

        column.Item().Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.RelativeColumn();
                columns.RelativeColumn();
                columns.RelativeColumn();
                columns.RelativeColumn(1.25f);
            });
            table.Header(header =>
            {
                foreach (var label in new[] { "If sold", "Units sold", "Unsold", "Cash result" })
                    header.Cell().Background(Tint).Padding(6).Text(label).Bold().FontColor(Muted);
            });
            foreach (var result in scenarios)
            {
                var signed = result.NetCash < 0 ? "-" : result.NetCash > 0 ? "+" : "";
                Cell(table.Cell(), $"{result.Percent}%");
                Cell(table.Cell(), $"{result.Sold:N0}");
                Cell(table.Cell(), $"{result.Remaining:N0}");
                Cell(table.Cell(), signed + Money(Math.Abs(result.NetCash)), result.NetCash < 0 ? Negative : Positive);
            }
        });
    }

    private static void Bar(ColumnDescriptor column, string label, string value, decimal fraction, string color)
    {
        column.Item().Row(row =>
        {
            row.Spacing(6);
            row.ConstantItem(47).Text(label).FontSize(8).FontColor(Muted);
            row.RelativeItem().AlignMiddle().Height(6).Background(Tint).Row(fill =>
            {
                if (fraction > 0) fill.RelativeItem((float)fraction).Background(color);
                if (fraction < 1) fill.RelativeItem((float)(1 - fraction));
            });
            row.ConstantItem(75).AlignRight().Text(value).FontSize(8).Bold();
        });
    }

    private static void Cell(IContainer container, string value, string color = Ink) =>
        container.BorderBottom(.5f).BorderColor(Border).Padding(6).Text(value).FontColor(color);

    private static void List(ColumnDescriptor column, string heading, IReadOnlyList<string> values)
    {
        column.Item().PaddingTop(3).Text(heading).Bold().FontColor(Purple);
        foreach (var value in values) column.Item().PaddingLeft(9).Text("- " + value).FontSize(9);
    }

    private static void AddParagraph(ColumnDescriptor column, string? text)
    {
        if (!string.IsNullOrWhiteSpace(text)) column.Item().Text(text).FontSize(9).FontColor(Muted);
    }

    private static string Money(decimal? value) => value is decimal amount ? $"JOD {amount:N2}" : "Unavailable";
    private static string Units(long? value) => value is long amount ? $"{amount:N0} units" : "Unavailable";
    private static string Empty(string? value, string fallback = "Unavailable") => string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
}
