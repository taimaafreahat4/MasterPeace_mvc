using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using StockMind.Models;

namespace StockMind.Services;

public sealed class DemandForecastPdfService
{
    private const string Navy = "#141E3D";
    private const string Muted = "#536381";
    private const string Purple = "#6134CB";
    private const string Border = "#E5DFF1";
    private const string Pale = "#F7F4FF";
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

    public byte[] Create(DemandForecastReport report, string storeName,
        DemandForecastAiInsight? insight, string aiStatus, string modelName)
    {
        _ = ArabicFontReady.Value;
        return Document.Create(document => document.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.MarginHorizontal(38);
            page.MarginVertical(32);
            page.DefaultTextStyle(style => style.FontFamily("Lato", "Noto Naskh Arabic").FontSize(9).FontColor(Navy));
            page.Header().Element(container => Header(container, storeName, report));
            page.Content().Element(container => Content(container, report, insight, aiStatus, modelName));
            page.Footer().PaddingTop(8).BorderTop(1).BorderColor(Border).Row(row =>
            {
                row.RelativeItem().Text("StockMind  ·  Seller demand report").FontSize(8).FontColor(Muted);
                row.AutoItem().Text(text =>
                {
                    text.Span("Page ").FontSize(8).FontColor(Muted);
                    text.CurrentPageNumber().FontSize(8).FontColor(Muted);
                    text.Span(" of ").FontSize(8).FontColor(Muted);
                    text.TotalPages().FontSize(8).FontColor(Muted);
                });
            });
        })).GeneratePdf();
    }

    private static void Header(IContainer container, string storeName, DemandForecastReport report)
    {
        container.PaddingBottom(10).BorderBottom(1).BorderColor(Border).Row(row =>
        {
            row.ConstantItem(150).Height(31).AlignMiddle().Image(BrandWordmark.Value).FitWidth();
            row.RelativeItem().PaddingLeft(10).Column(column =>
            {
                column.Item().Text(string.IsNullOrWhiteSpace(storeName) ? "Seller forecast report" : storeName)
                    .FontSize(9).Bold().FontColor(Navy);
            });
            row.AutoItem().AlignRight().Column(column =>
            {
                column.Item().Text("Demand forecast").FontSize(9).Bold().FontColor(Purple);
                column.Item().Text(report.RefreshedAtUtc.ToString("dd MMM yyyy · HH:mm 'UTC'"))
                    .FontSize(8).FontColor(Muted);
            });
        });
    }

    private static void Content(IContainer container, DemandForecastReport report,
        DemandForecastAiInsight? insight, string aiStatus, string modelName)
    {
        var planning = new DemandForecastPlanning(report);
        var selected = planning.Selected;
        container.PaddingTop(14).Column(column =>
        {
            column.Spacing(8);
            column.Item().Column(title =>
            {
                title.Item().Text(report.ProductName).FontSize(22).Bold().FontColor(Navy);
                title.Item().Text($"{report.Category}  ·  {report.ScopeName}  ·  {report.HorizonDays}-day planning horizon")
                    .FontSize(9).FontColor(Muted);
                title.Item().Text($"Sales window: up to 365 days of Jordan-local delivered sales, ending {report.RefreshedAtUtc:dd MMM yyyy}")
                    .FontSize(8).FontColor(Muted);
            });

            column.Item().Row(row =>
            {
                row.Spacing(8);
                Metric(row.RelativeItem(), "Expected demand", Units(selected.Expected), "Rounded whole-unit estimate");
                Metric(row.RelativeItem(), "Free stock now", Units(planning.FreeStock), selected.Coverage);
                Metric(row.RelativeItem(), "Forecast period", $"{report.HorizonDays} days", "Selected horizon");
            });

            var graphCaption = report.HasSalesEvidence
                ? $"Based on {Value(report.SalesLast30Days)} units delivered in 30 days. The bars compare recorded sales, expected demand and free stock now in total units."
                : "An estimate requires delivered sales in the selected scope.";
            ChartSection(column, "Sales, demand and available stock", graphCaption,
                DemandForecastChartBuilder.Timeline(report));

            column.Item().Row(row =>
            {
                if (selected.Expected is int expected)
                {
                    var covered = planning.FreeStock >= expected;
                    var difference = Math.Abs(planning.FreeStock - expected);
                    body.Item().Background(covered ? "#E5F7EE" : "#FFEBEC").Padding(9)
                        .Text(covered
                            ? $"Stock is enough for this period. About {difference:N0} units should remain after expected sales."
                            : $"Stock may not cover expected sales. You may need about {difference:N0} more units.")
                        .FontSize(9).Bold().FontColor(covered ? Positive : Negative);
                    body.Item().PaddingTop(7).Row(row =>
                    {
                        row.Spacing(8);
                        Metric(row.RelativeItem(), "Available to sell", Units(planning.FreeStock), "After reserved stock");
                        Metric(row.RelativeItem(), "Expected sales", Units(expected), $"Next {report.HorizonDays} days");
                        Metric(row.RelativeItem(), covered ? "Estimated stock left" : "Estimated shortage",
                            Units(difference), covered ? "If sales match the estimate" : "To cover the estimate");
                    });
                    body.Item().PaddingTop(5).Text($"On hand: {Units(report.Available)}  ·  Reserved: {Units(report.Reserved)}  ·  Incoming: {Units(report.Incoming)}")
                        .FontSize(8).FontColor(Muted);
                }
                else
                {
                    body.Item().Text("There is not enough recorded sales history to estimate demand yet.").FontSize(9).FontColor(Muted);
                    body.Item().Text($"Available to sell: {Units(planning.FreeStock)}. Keep recording delivered orders and review this report again later.")
                        .FontSize(8.5f).FontColor(Navy);
                }
            }));

            var graphCaption = report.Statistics is { } statistics
                ? $"{statistics.Model} model. {statistics.Confidence} confidence. Backtest error: {(statistics.Wape is double w ? w.ToString("P0") : "not available")}. The chart shows whole-unit sales estimates for each of the next twelve full calendar months."
                : "An estimate requires at least 28 days of history and 10 delivered units in 90 days.";
            if (report.Statistics is not null)
                ChartSection(column, "Monthly sales forecast · next 12 months", graphCaption,
                    DemandForecastChartBuilder.ForecastTimeline(report));
            else
                column.Item().Text(graphCaption).FontSize(8).FontColor(Muted);

            if (report.Statistics is { } forecastStats)
            {
                column.Item().Element(section => SectionBox(section, "What is driving this forecast?", body =>
                {
                    body.Item().Text($"Model: {forecastStats.Model}  ·  Data quality: {forecastStats.Confidence}  ·  History: {forecastStats.History.Count} days")
                        .FontSize(8).FontColor(Muted);
                    if (forecastStats.Wape is double error)
                        body.Item().Text($"Backtest error: {error:P0}. This measures how far earlier estimates were from recorded sales.")
                            .FontSize(8).FontColor(Muted);
                    foreach (var driver in forecastStats.Drivers)
                    {
                        body.Item().Row(row =>
                        {
                            row.RelativeItem().Text(driver.Name).FontSize(8.5f).Bold().FontColor(Navy);
                            row.AutoItem().Text(driver.Applied ? "Included" : "Not applied").FontSize(7.5f)
                                .Bold().FontColor(driver.Applied ? Positive : Muted);
                        });
                        body.Item().Text(driver.Detail).FontSize(8).FontColor(Muted);
                    }
                    body.Item().Text($"Data source: {report.SalesDateBasis}. {report.EvidenceMessage}").FontSize(8).FontColor(Muted);
                }));
            }

            column.Item().Element(section => SectionBox(section, "The same product over other periods", body =>
            {
                body.Item().Text("Each whole-unit estimate is compared with free stock today.").FontSize(8).FontColor(Muted);
                body.Item().Table(table =>
                {
                    table.ColumnsDefinition(columns =>
                    {
                        columns.RelativeColumn(1.2f);
                        columns.RelativeColumn();
                        columns.RelativeColumn(1.65f);
                    });
                    table.Header(header =>
                    {
                        foreach (var label in new[] { "Period", "Expected units", "Stock coverage now" })
                            TableHeader(header.Cell(), label);
                    });
                    foreach (var item in planning.Horizons)
                    {
                        var active = report.HorizonDays == item.Days;
                        TableCell(table.Cell(), $"{item.Days} days", active);
                        TableCell(table.Cell(), Value(item.Expected), active);
                        TableCell(table.Cell(), item.Coverage, active);
                    }
                });
            }));

            if (report.Locations.Count > 0)
            {
                column.Item().EnsureSpace(76).Element(section => SectionBox(section, "Location breakdown", body =>
                {
                    body.Item().Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.RelativeColumn(2.3f);
                            columns.RelativeColumn(1f);
                            columns.RelativeColumn(1f);
                            columns.RelativeColumn(1f);
                            columns.RelativeColumn(1.15f);
                        });
                        table.Header(header =>
                        {
                            foreach (var label in new[] { "Location", "On hand", "Reserved", "Incoming", "Sold / 30d" })
                                TableHeader(header.Cell(), label);
                        });
                        foreach (var location in report.Locations)
                        {
                            TableCell(table.Cell(), location.LocationName);
                            TableCell(table.Cell(), Value(location.Available));
                            TableCell(table.Cell(), Value(location.Reserved));
                            TableCell(table.Cell(), Value(location.Incoming));
                            TableCell(table.Cell(), Value(location.SalesLast30Days));
                        }
                    });
                }));
            }

            if (insight is not null || !string.IsNullOrWhiteSpace(aiStatus))
            {
                column.Item().EnsureSpace(54).Element(section => SectionBox(section, "AI interpretation", body =>
                {
                    if (insight is null)
                    {
                        body.Item().Text(aiStatus).FontSize(9).FontColor(Muted);
                        return;
                    }
                    body.Item().Text($"Local model {modelName}  ·  Data coverage {insight.Confidence}")
                        .FontSize(8).Bold().FontColor(Purple);
                    body.Item().Text(insight.ExecutiveSummary).FontSize(10).Bold().FontColor(Navy);
                    body.Item().Text(insight.SalesInterpretation).FontSize(8.5f).FontColor(Navy);
                    body.Item().Text(insight.InventoryAdvice).FontSize(8.5f).FontColor(Navy);
                    foreach (var action in insight.KeyActions.Take(3))
                        body.Item().Text($"- {action}").FontSize(8.5f).FontColor(Navy);
                    body.Item().Text(insight.DataLimitations).FontSize(8).FontColor(Muted);
                }));
            }
        });
    }

    private static void Metric(IContainer container, string label, string value, string note)
    {
        container.Border(1).BorderColor(Border).Background(Pale).Padding(9).Column(column =>
        {
            column.Item().Text(label.ToUpperInvariant()).FontSize(7).Bold().FontColor(Muted);
            column.Item().PaddingTop(5).Text(value).FontSize(13).Bold().FontColor(Navy);
            column.Item().PaddingTop(3).Text(note).FontSize(7).FontColor(Muted);
        });
    }

    private static void ChartSection(ColumnDescriptor column, string title, string subtitle, string svg)
    {
        column.Item().Element(section => SectionBox(section, title, body =>
        {
            body.Item().Text(subtitle).FontSize(8).FontColor(Muted);
            body.Item().PaddingTop(4).AlignCenter().MaxWidth(405).Svg(svg).FitWidth();
        }));
    }

    private static IContainer SectionBox(IContainer container, string title, Action<ColumnDescriptor> content)
    {
        container.Border(1).BorderColor(Border).Background(Colors.White).Padding(10).Column(column =>
        {
            column.Spacing(4);
            column.Item().Text(title).FontSize(10).Bold().FontColor(Navy);
            content(column);
        });
        return container;
    }

    private static void TableHeader(IContainer container, string value) =>
        container.Background("#F0ECFA").PaddingVertical(5).PaddingHorizontal(6).Text(value)
            .FontSize(7).Bold().FontColor(Navy);

    private static string Value(long? quantity) => quantity is long value ? value.ToString("N0") : "Unavailable";
    private static string Units(long? quantity) => quantity is long value ? $"{value:N0} units" : "Unavailable";

    private static void TableCell(IContainer container, string value, bool active = false) =>
        container.Background(active ? Pale : Colors.White).BorderBottom(1).BorderColor(Border)
            .PaddingVertical(4).PaddingHorizontal(6).Text(value)
            .FontSize(8).FontColor(Navy);
}
