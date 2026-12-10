using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using StockMind.Models;

namespace StockMind.Services;

public static class PurchaseAnalysisCharts
{
    private const string Purple = "#6942D0";
    private const string Ink = "#182443";
    private const string Muted = "#536381";
    private const string Grid = "#E2DAF1";
    private const string Green = "#167657";
    private const string Red = "#AC3B55";

    public static string Radar(PurchaseFit fit)
    {
        var factors = fit.Factors;
        if (factors.Count < 3) return "";
        var chart = Start(410, 244, "Purchase fit radar");
        var gridRadii = new[] { 27, 58, 89 };
        foreach (var radius in gridRadii.Reverse())
        {
            var ring = string.Join(" ", Enumerable.Range(0, factors.Count).Select(i => OnAxis(i, radius, factors.Count).Coordinates));
            chart.Append($"<polygon points='{ring}' fill='{(radius == 89 ? "#F7F3FF" : "none")}' stroke='{Grid}'/>");
        }

        var center = new Point(205, 118);
        for (var i = 0; i < factors.Count; i++)
        {
            var factor = factors[i];
            DrawLine(chart, center, OnAxis(i, 89, factors.Count), Grid, 1, factor.Level == PurchaseFitLevel.Unknown ? "3 3" : null);
            var label = OnAxis(i, 109, factors.Count);
            var anchor = label.X < center.X - 15 ? "end" : label.X > center.X + 15 ? "start" : "middle";
            var heading = factor.Label switch
            {
                "Net margin" => "Profit",
                "Stock coverage" or "Stock overlap" => "Stock",
                "Trend and season" => "Season",
                "Competition" => "Other prices",
                "Location and channel" => "Where you sell",
                "Cash exposure" => "Budget",
                "Product and supplier" => "Supplier",
                _ => factor.Label
            };
            DrawText(chart, label with { Y = label.Y + 5 }, heading, Ink, 11, anchor, bold: true);
        }

        var points = factors.Select((factor, i) => factor.Level == PurchaseFitLevel.Unknown
            ? (Point?)null : OnAxis(i, gridRadii[(int)factor.Level], factors.Count)).ToArray();
        if (points.All(point => point.HasValue))
        {
            var area = string.Join(" ", points.Select(point => point!.Value.Coordinates));
            chart.Append($"<polygon points='{area}' fill='#E6DCFA' stroke='{Purple}' stroke-width='2.4'/>");
        }
        else
        {
            for (var i = 0; i < points.Length; i++)
                if (points[i] is Point from && points[(i + 1) % points.Length] is Point to)
                    DrawLine(chart, from, to, Purple, 2.4);
        }

        for (var i = 0; i < points.Length; i++)
        {
            if (points[i] is not Point point) continue;
            var color = factors[i].Level switch
            {
                PurchaseFitLevel.Favorable => Green,
                PurchaseFitLevel.Unfavorable => Red,
                _ => "#9A620B"
            };
            DrawDot(chart, point, color, 5.5);
        }
        return chart.Append("</svg>").ToString();
    }

    public static string CashRecovery(PurchaseAnalysisReport report)
    {
        if (report.Quantity is not > 0 || report.ProceedsPerSale is not > 0 || report.Investment is not > 0) return "";
        var quantity = report.Quantity.Value;
        var price = report.ProceedsPerSale.Value;
        var investment = report.Investment.Value;
        var profit = quantity * price - investment;
        var chart = Start(485, 205, "Cash recovery as units sell");
        const int left = 34, right = 451, top = 28, bottom = 158;
        var maximum = Math.Max(0, profit);
        var zero = top + (bottom - top) * (double)(maximum / (maximum + investment));

        Point Plot(decimal sold) => new(left + (right - left) * (double)(sold / quantity),
            top + (bottom - top) * (double)((maximum + investment - sold * price) / (maximum + investment)));
        var opening = Plot(0);
        var closing = Plot(quantity);
        var zeroLeft = new Point(left, zero);
        var zeroRight = new Point(right, zero);
        var recoversCost = profit >= 0;
        var crossing = recoversCost ? Plot(investment / price) : zeroRight;
        var lossEnd = recoversCost ? crossing : closing;
        chart.Append($"<polygon points='{zeroLeft.Coordinates} {opening.Coordinates} {lossEnd.Coordinates} {crossing.Coordinates}' fill='#FBEAF0'/>");
        if (profit > 0)
            chart.Append($"<polygon points='{crossing.Coordinates} {closing.Coordinates} {zeroRight.Coordinates}' fill='#DFF5EC'/>");
        DrawLine(chart, zeroLeft, zeroRight, "#9187AA", 1, "4 4");
        DrawLine(chart, opening, new(right, bottom), Grid, 1);
        DrawLine(chart, opening, lossEnd, Red, 3);
        if (profit > 0) DrawLine(chart, crossing, closing, Green, 3);
        DrawText(chart, new(left, 19), "Cash net of order cost", Muted, 14);
        DrawText(chart, new(right + 6, zero + 4), "0", Muted, 14);
        DrawText(chart, new(left, 180), "0 sold", Muted, 14);
        DrawText(chart, new(right, 180), $"{quantity:N0} sold", Muted, 14, "end");
        if (recoversCost)
            DrawDot(chart, Plot(Math.Ceiling(investment / price)), Green, 5.5);
        if (report.CommittedToNewProduct is > 0)
            DrawDot(chart, Plot(report.CommittedToNewProduct.Value), Purple, 5.5);
        return chart.Append("</svg>").ToString();
    }

    private static Point OnAxis(int axis, double radius, int count)
    {
        var angle = (axis * 2 * Math.PI / count) - Math.PI / 2;
        return new Point(205 + radius * Math.Cos(angle), 118 + radius * Math.Sin(angle));
    }

    private static StringBuilder Start(int width, int height, string title) =>
        new($"<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 {width} {height}' width='{width}' height='{height}' role='img'><title>{title}</title>");

    private static void DrawLine(StringBuilder chart, Point from, Point to, string color, double width, string? dash = null)
    {
        chart.Append($"<line x1='{Number(from.X)}' y1='{Number(from.Y)}' x2='{Number(to.X)}' y2='{Number(to.Y)}' stroke='{color}' stroke-width='{Number(width)}'");
        if (dash is not null) chart.Append($" stroke-dasharray='{dash}'");
        chart.Append("/>");
    }

    private static void DrawText(StringBuilder chart, Point point, string text, string color, int size, string anchor = "start", bool bold = false) =>
        chart.Append($"<text x='{Number(point.X)}' y='{Number(point.Y)}' text-anchor='{anchor}' font-family='Lato, Arial, sans-serif' font-size='{size}' font-weight='{(bold ? 700 : 400)}' fill='{color}'>{HtmlEncoder.Default.Encode(text)}</text>");

    private static void DrawDot(StringBuilder chart, Point point, string color, double size) =>
        chart.Append($"<circle cx='{Number(point.X)}' cy='{Number(point.Y)}' r='{Number(size)}' fill='{color}' stroke='white' stroke-width='2'/>");

    private static string Number(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    private readonly record struct Point(double X, double Y)
    {
        public string Coordinates => $"{Number(X)},{Number(Y)}";
    }
}
