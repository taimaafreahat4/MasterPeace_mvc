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

    public byte[] Create(DemandForecastReport report, string storeName,
        DemandForecastAiInsight? insight, string aiStatus, string modelName)
    {
        return Document.Create(document => document.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.MarginHorizontal(38);
            page.MarginVertical(32);
            page.DefaultTextStyle(style => style.FontFamily("Lato").FontSize(9).FontColor(Navy));
            page.Header().Element(container => Header(container, storeName, report));
            page.Content().Element(container => Content(container, report, insight, aiStatus, modelName));
            page.Footer().PaddingTop(8).BorderTop(1).BorderColor(Border).Row(row =>
            {
                row.RelativeItem().Text("STOCK MIND  ·  Seller demand report").FontSize(8).FontColor(Muted);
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
            row.ConstantItem(34).Height(34).Background(Purple).AlignCenter().AlignMiddle()
                .Text("S").FontSize(21).Bold().FontColor(Colors.White);
            row.RelativeItem().PaddingLeft(10).Column(column =>
            {
                column.Item().Text("Stock Mind").FontSize(14).Bold().FontColor(Navy);
                column.Item().Text(string.IsNullOrWhiteSpace(storeName) ? "Seller forecast report" : storeName)
                    .FontSize(8).FontColor(Muted);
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
                title.Item().Text($"Sales window: {report.WindowStartUtc:dd MMM yyyy} to {report.RefreshedAtUtc:dd MMM yyyy} UTC")
                    .FontSize(8).FontColor(Muted);
            });

            if (planning.UsesSimulatedSales)
                column.Item().Background(Pale).Padding(8).Text("Sales data note. This forecast uses simulated deliveries for testing.")
                    .FontSize(8).FontColor(Muted);

            column.Item().Row(row =>
            {
                row.Spacing(8);
                Metric(row.RelativeItem(), "Low", Units(selected.Low), "Slower pace");
                Metric(row.RelativeItem(), "Expected", Units(selected.Expected), "Recent pace");
                Metric(row.RelativeItem(), "High", Units(selected.High), "Faster pace");
                Metric(row.RelativeItem(), "Free stock now", Units(planning.FreeStock), selected.Coverage);
            });

            var graphCaption = report.HasSalesEvidence
                ? $"Average units per day. {Value(report.SalesLast30Days)} units delivered in 30 days. Dashed line shows expected demand, with a shaded low-to-high range."
                : "Recorded deliveries over the past 30 days. An estimate requires delivered sales in the selected scope.";
            ChartSection(column, "Units delivered, and what comes next", graphCaption,
                DemandForecastChartBuilder.Timeline(report));

            column.Item().Row(row =>
            {
                row.Spacing(9);
                row.RelativeItem().Element(section => SectionBox(section, "Will my stock be enough?", body =>
                {
                    body.Item().Text($"{Units(report.Available)} on hand  /  {Units(report.Reserved)} reserved").FontSize(8.5f);
                    body.Item().Text($"{Units(planning.FreeStock)} free now  /  {Units(report.Incoming)} incoming").FontSize(8.5f).Bold();
                    body.Item().Text(planning.StockSummary).FontSize(8).FontColor(Muted);
                }));
                row.RelativeItem().Element(section => SectionBox(section, "Where this forecast comes from", body =>
                {
                    body.Item().Text($"{planning.PeriodsWithSales} of {report.SalesHistory.Count} six-day periods had delivered sales.").FontSize(8.5f);
                    body.Item().Text(report.SalesDateBasis).FontSize(8).FontColor(Muted);
                    body.Item().Text(report.EvidenceMessage).FontSize(8).FontColor(Muted);
                }));
            });

            column.Item().Element(section => SectionBox(section, "The same product over other periods", body =>
            {
                body.Item().Text("Stock coverage compares each scenario with free stock today.").FontSize(8).FontColor(Muted);
                body.Item().Table(table =>
                {
                    table.ColumnsDefinition(columns =>
                    {
                        columns.RelativeColumn(1.2f);
                        columns.RelativeColumn();
                        columns.RelativeColumn();
                        columns.RelativeColumn();
                        columns.RelativeColumn(1.65f);
                    });
                    table.Header(header =>
                    {
                        foreach (var label in new[] { "Period", "Low", "Expected", "High", "Stock coverage now" })
                            TableHeader(header.Cell(), label);
                    });
                    foreach (var item in planning.Horizons)
                    {
                        var active = report.HorizonDays == item.Days;
                        TableCell(table.Cell(), $"{item.Days} days", active);
                        TableCell(table.Cell(), Value(item.Low), active);
                        TableCell(table.Cell(), Value(item.Expected), active);
                        TableCell(table.Cell(), Value(item.High), active);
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
