using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using StockMind.Models;
using StockMind.Models.Database;

namespace StockMind.Services;

internal static class AdminReportPdf
{
    private static readonly Lazy<bool> ArabicFont = new(() =>
    {
        using var stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "App_Data", "Fonts", "NotoNaskhArabic-Regular.ttf"));
        QuestPDF.Drawing.FontManager.RegisterFontFromStream(stream);
        return true;
    });

    private static string Money(decimal value) => value.ToString("N2", CultureInfo.InvariantCulture);
    private static string Dates(StoreReportFilters f) => $"{f.From:yyyy-MM-dd} – {f.To:yyyy-MM-dd} · {f.OrderStatus ?? "All paid orders"} · JOD";
    private static string Search(string? q) => string.IsNullOrWhiteSpace(q) ? "" : $" · Search: {q.Trim()}";

    public static byte[] Financial(FinancialReportPage report, decimal funds, string? q) =>
        Render("Financial reports", report.Period + " · JOD", content =>
        {
            content.Item().Text($"Total received: {Money(funds + report.SubscriptionIncome)}     AI subscriptions: {Money(report.SubscriptionIncome)}     Commission earned: {Money(report.Statements.Sum(s => s.Commission))}");
            Section(content, "Payment history · " + report.Type, ["Date", "Type", "Seller", "Plan / month", "Reference", "Status", "Amount"],
                report.VisiblePayments.Select(p => new[] { p.PaidAt.ToString("dd MMM yyyy"),
                    p.Type == "commission" ? "Commission" : "Subscription", p.Store, p.Description,
                    p.Reference, "Paid", $"{Money(p.Amount)} {p.Currency}" }), q);
            Section(content, "Monthly statements", ["Store", "Month", "Units", "Net sales", "Platform", "Seller", "Status"],
                report.Statements.Select(s => new[] { s.Store, s.Month.ToString("yyyy-MM"), s.Units.ToString(),
                    Money(s.Sales), Money(s.Commission), Money(s.Sales - s.Commission), s.Finalized ? "Closed" : "In progress" }));
        });

    public static byte[] Stores(StoreReportsPage report, string? q) =>
        Render("Seller sales reports", Dates(report.Filters), content =>
        {
            content.Item().Text($"Period totals · Units sold: {report.SoldUnits}     Net product sales: {Money(report.NetProductSales)}     Commission: {Money(report.Commission)}");
            Section(content, "Sellers", ["Store", "Seller", "Units", "Net sales", "Commission", "Seller share"],
                report.Stores.Select(s => new[] { s.StoreName, s.SellerName, s.SoldUnits.ToString(), Money(s.NetProductSales),
                    Money(s.Commission), Money(s.SellerEarnings) }), q);
        });

    public static byte[] Store(StoreReportsDetail model, string? q) =>
        Render(model.Store.StoreName, Dates(model.Filters), content =>
        {
            content.Item().Text($"Period totals · Units sold: {model.SoldUnits}     Paid orders: {model.PaidOrderCount}     Net sales: {Money(model.NetSales)}     Commission: {Money(model.Commission)}     Seller share: {Money(model.SellerEarnings)}");
            Section(content, "Products sold", ["Product", "Category", "Units", "Available", "Gross sales", "Commission", "Seller share"],
                model.Products.Select(p => new[] { p.Name, p.Category, p.Sold.ToString(), p.Available.ToString(),
                    Money(p.GrossSales), Money(p.Commission), Money(p.SellerEarnings) }), q);
            Section(content, "Monthly statements", ["Month", "Net sales", "Commission", "Collected", "Still due", "Status"],
                model.Statements.Select(s => new[] { s.StatementMonth.ToString("yyyy-MM"), Money(s.NetProductSales),
                    Money(s.CommissionAmount), Money(s.SettledAmount), Money(Math.Max(0, s.OutstandingAmount)),
                    s.FinalizedAt is null ? "In progress" : s.OutstandingAmount > 0 ? "Awaiting payment" : "Settled" }));
            Section(content, "Order history", ["Order", "Date", "Products", "Units", "Status", "Sales"],
                model.Orders.Select(o => new[] { o.OrderNumber, o.PaidAt.ToString("yyyy-MM-dd"), o.Products,
                    o.Quantity.ToString(), o.OrderStatus, Money(o.GrossSales) }));
            content.Item().Text($"AI subscription payments: {Money(model.AiSubscriptionRevenue)} JOD");
        });

    public static byte[] Statement(StatementDetail model)
    {
        var s = model.Statement;
        return Render("Monthly statement · " + s.StoreNameSnapshot, $"{s.StatementMonth:yyyy-MM} · {s.StatementStatus} · JOD", content =>
        {
            content.Item().Text($"Net sales: {Money(s.NetProductSales)}     Commission: {Money(s.CommissionAmount)}     Seller earnings: {Money(s.SellerEarnings)}     Balance: {Money(s.OutstandingAmount)}");
            Section(content, "Entries", ["Date UTC", "Type", "Order / product", "Units", "Net", "Commission", "Seller", "Payment"],
                model.Entries.Select(e => new[] { e.EligibilityAt.ToString("yyyy-MM-dd HH:mm"), e.EntryType,
                    $"{e.OrderId} · {e.ProductNameSnapshot}", e.Quantity.ToString(), Money(e.NetProductSales),
                    Money(e.CommissionAmount), Money(e.SellerEarnings), e.PaymentStatusSnapshot }));
            Section(content, "Receipts", ["Recorded UTC", "Amount", "Method", "Reference", "Status", "Confirmed UTC"],
                model.Settlements.Select(r => new[] { r.RecordedAt.ToString("yyyy-MM-dd HH:mm"), Money(r.Amount),
                    r.PaymentMethod, r.ExternalReference, r.ReceiptStatus, r.ConfirmedAt?.ToString("yyyy-MM-dd HH:mm") }));
        });
    }

    public static byte[] Orders(IEnumerable<Order> orders, string? status, string? q)
    {
        status = status == "completed" ? "delivered" : status;
        var rows = orders.Where(o => string.IsNullOrEmpty(status) || status == "all" || o.OrderStatus == status)
            .Select(o => new[] { o.OrderNumber, o.ShippingName, string.Join(", ", o.OrderItems.Select(i => i.Seller.StoreName).Distinct()),
                "JOD " + Money(o.GrandTotal), o.CreatedAt.ToString("yyyy-MM-dd"), o.OrderStatus });
        return Render("Orders", "Latest 100 · " + (status ?? "all"), content =>
            Section(content, "Orders", ["Order", "Buyer", "Store", "Amount", "Date", "Status"], rows, q));
    }

    private static byte[] Render(string title, string period, Action<ColumnDescriptor> compose)
    {
        _ = ArabicFont.Value;
        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4.Landscape());
            page.Margin(32);
            page.DefaultTextStyle(t => t.FontFamily("Lato", "Noto Naskh Arabic").FontSize(9).FontColor("#191D33"));
            page.Header().PaddingBottom(12).Column(header =>
            {
                header.Item().Text("StockMind   /   " + title).SemiBold().FontSize(17).FontColor("#663598");
                header.Item().Text(period);
            });
            page.Content().Column(content =>
            {
                content.Spacing(10);
                compose(content);
            });
            page.Footer().AlignRight().Text(t =>
            {
                t.CurrentPageNumber();
                t.Span(" / ");
                t.TotalPages();
            });
        })).GeneratePdf();
    }

    private static void Section(ColumnDescriptor content, string title, string[] columns, IEnumerable<string?[]> rows, string? q = null)
    {
        content.Item().EnsureSpace(72).Text(title + Search(q)).SemiBold().FontSize(12);
        content.Item().Table(table =>
        {
            table.ColumnsDefinition(widths =>
            {
                foreach (var _ in columns) widths.RelativeColumn();
            });
            table.Header(header =>
            {
                foreach (var label in columns)
                    header.Cell().Background("#EEE4F8").Padding(6).Text(label).SemiBold();
            });
            var any = false;
            foreach (var row in rows)
            {
                if (!string.IsNullOrWhiteSpace(q) && !string.Join(" ", row).Contains(q.Trim(), StringComparison.OrdinalIgnoreCase)) continue;
                any = true;
                foreach (var value in row)
                    table.Cell().BorderBottom(0.5f).BorderColor("#E7E3EE").Padding(6).Text(value ?? "—");
            }
            if (!any) table.Cell().ColumnSpan((uint)columns.Length).Padding(8).Text("No matching records.");
        });
    }
}
