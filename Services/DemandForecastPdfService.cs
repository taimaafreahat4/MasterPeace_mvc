using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using StockMind.Models;

namespace StockMind.Services;

public sealed class DemandForecastPdfService
{
    private const string Navy = "#122448";
    private const string Muted = "#63718A";
    private const string Purple = "#6835E8";
    private const string Border = "#E4E8F1";
    private const string Pale = "#F7F5FC";

    public byte[] Create(DemandForecastReport report, string storeName,
        DemandForecastAiInsight? insight, string aiStatus, string modelName)
    {
        return Document.Create(document => document.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.MarginHorizontal(38);
            page.MarginVertical(32);
            page.DefaultTextStyle(style => style.FontFamily("Arial").FontSize(9).FontColor(Navy));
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
                column.Item().Text("STOCK MIND").FontSize(13).Bold().FontColor(Navy).LetterSpacing(.5f);
                column.Item().Text(string.IsNullOrWhiteSpace(storeName) ? "Seller forecast report" : storeName)
                    .FontSize(8).FontColor(Muted);
            });
            row.AutoItem().AlignRight().Column(column =>
            {
                column.Item().Text("DEMAND FORECAST").FontSize(8).Bold().FontColor(Purple).LetterSpacing(.8f);
                column.Item().Text(report.RefreshedAtUtc.ToString("dd MMM yyyy · HH:mm 'UTC'"))
                    .FontSize(8).FontColor(Muted);
            });
        });
    }

    private static void Content(IContainer container, DemandForecastReport report,
        DemandForecastAiInsight? insight, string aiStatus, string modelName)
    {
        container.PaddingTop(14).Column(column =>
        {
            column.Spacing(11);
            column.Item().Column(title =>
            {
                title.Item().Text(report.ProductName).FontSize(22).Bold().FontColor(Navy);
                title.Item().Text($"{report.Category}  ·  {report.ScopeName}  ·  {report.HorizonDays}-day planning horizon")
                    .FontSize(9).FontColor(Muted);
                title.Item().Text($"SKU: {report.Sku ?? "Not provided"}   |   History: {report.WindowStartUtc:dd MMM yyyy} – {report.RefreshedAtUtc:dd MMM yyyy} UTC")
                    .FontSize(8).FontColor(Muted);
            });

            column.Item().Row(row =>
            {
                row.Spacing(8);
                Metric(row.RelativeItem(), "Delivered · 30 days", report.HasSalesEvidence ? $"{report.SalesLast30Days.GetValueOrDefault():N0} units" : "No evidence", report.HasSalesEvidence ? "Recorded sales" : "No item-level evidence");
                Metric(row.RelativeItem(), "Forecast midpoint", report.ForecastMidpoint is int midpoint ? $"{midpoint:N0} units" : "Unavailable", $"{report.HorizonDays}-day horizon");
                Metric(row.RelativeItem(), "Planning range", report.ForecastLow is int low && report.ForecastHigh is int high ? $"{low:N0}–{high:N0}" : "Unavailable", "Low to high scenario");
                Metric(row.RelativeItem(), "Free stock", $"{Math.Max(0, report.Available - report.Reserved):N0} units", $"{report.Reserved:N0} reserved · {report.Incoming:N0} incoming");
            });

            ChartSection(column, "Delivered sales history", "Actual units by six-day period · seller order history", DemandForecastChartBuilder.SalesHistory(report), 145);
            ChartSection(column, "Forecast scenario and available stock", "The purple band is a ±20% planning scenario, not a confidence interval.", DemandForecastChartBuilder.ForecastRange(report), 112);

            column.Item().Element(section => SectionBox(section, "Location breakdown", body =>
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
                        TableHeader(header.Cell(), "LOCATION");
                        TableHeader(header.Cell(), "AVAILABLE");
                        TableHeader(header.Cell(), "RESERVED");
                        TableHeader(header.Cell(), "INCOMING");
                        TableHeader(header.Cell(), "SOLD · 30D");
                    });
                    foreach (var location in report.Locations)
                    {
                        TableCell(table.Cell(), location.LocationName);
                        TableCell(table.Cell(), location.Available.ToString("N0"));
                        TableCell(table.Cell(), location.Reserved.ToString("N0"));
                        TableCell(table.Cell(), location.Incoming.ToString("N0"));
                        TableCell(table.Cell(), location.SalesLast30Days?.ToString("N0") ?? "Unknown");
                    }
                });
                body.Item().PaddingTop(5).Text(report.EvidenceMessage).FontSize(8).FontColor(Muted);
            }));

            column.Item().Element(section => SectionBox(section, "AI interpretation", body =>
            {
                if (insight is null)
                {
                    body.Item().Text(aiStatus).FontSize(9).FontColor(Muted);
                    body.Item().PaddingTop(4).Text("The inventory totals, sales history, and forecast figures in this report are still calculated from Stock Mind database records.")
                        .FontSize(8).FontColor(Muted);
                    return;
                }
                body.Item().Text($"Local model: {modelName}  ·  Data coverage: {insight.Confidence}")
                    .FontSize(8).Bold().FontColor(Purple);
                body.Item().PaddingTop(4).Text(insight.ExecutiveSummary).FontSize(10).Bold().FontColor(Navy);
                body.Item().PaddingTop(5).Text(insight.SalesInterpretation).FontSize(8.5f).FontColor(Navy);
                body.Item().PaddingTop(5).Text(insight.InventoryAdvice).FontSize(8.5f).FontColor(Navy);
                if (insight.KeyActions.Count > 0)
                {
                    body.Item().PaddingTop(5).Text("Suggested next steps").FontSize(8).Bold().FontColor(Purple);
                    foreach (var action in insight.KeyActions.Take(3))
                        body.Item().PaddingTop(2).Text($"•  {action}").FontSize(8.5f).FontColor(Navy);
                }
                body.Item().PaddingTop(5).Text($"Data limits: {insight.DataLimitations}").FontSize(8).FontColor(Muted);
            }));

            column.Item().Element(section => SectionBox(section, "Data sources and method", body =>
            {
                body.Item().Text("Source: this seller's delivered Stock Mind order lines, shipment records, inventory totals, and product-location inventory. No external market feed is used.")
                    .FontSize(8).FontColor(Navy);
                body.Item().PaddingTop(3).Text($"Sales date: {report.SalesDateBasis}")
                    .FontSize(8).FontColor(Muted);
                body.Item().PaddingTop(3).Text("Method: the horizon estimate scales the latest 30-day observed delivered units linearly; the low/high range is ±20%. It is a simple planning scenario, not a learned statistical model or guarantee.")
                    .FontSize(8).FontColor(Muted);
                body.Item().PaddingTop(3).Text("Unknown fulfillment locations are not assigned to a branch. Available, reserved, and incoming quantities reflect the latest database snapshot at report generation.")
                    .FontSize(8).FontColor(Muted);
            }));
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

    private static void ChartSection(ColumnDescriptor column, string title, string subtitle, string svg, float height)
    {
        column.Item().Element(section => SectionBox(section, title, body =>
        {
            body.Item().Text(subtitle).FontSize(8).FontColor(Muted);
            body.Item().PaddingTop(4).Height(height).Svg(svg);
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

    private static void TableCell(IContainer container, string value) =>
        container.BorderBottom(1).BorderColor(Border).PaddingVertical(5).PaddingHorizontal(6).Text(value)
            .FontSize(8).FontColor(Navy);
}

