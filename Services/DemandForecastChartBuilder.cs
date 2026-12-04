using System.Globalization;
using System.Text;
using StockMind.Models;

namespace StockMind.Services;

/// <summary>Creates small, dependency-free SVG charts shared by the forecast page and its PDF.</summary>
public static class DemandForecastChartBuilder
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public static string SalesHistory(DemandForecastReport report)
    {
        const double left = 66, top = 20, width = 690, height = 152;
        var points = report.SalesHistory;
        var maxValue = Math.Max(1, points.Count == 0 ? 0 : points.Max(point => point.DeliveredUnits));
        var roundedMax = Math.Max(1, (int)Math.Ceiling(maxValue / 4d) * 4);
        var output = new StringBuilder("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 800 235\" role=\"img\" aria-label=\"Delivered units over the last 30 days\">");
        output.Append("<defs><linearGradient id=\"sales\" x1=\"0\" x2=\"0\" y1=\"0\" y2=\"1\"><stop stop-color=\"#8a4df6\"/><stop offset=\"1\" stop-color=\"#5725d8\"/></linearGradient></defs>");
        for (var tick = 0; tick <= 4; tick++)
        {
            var y = top + height - height * tick / 4d;
            var value = roundedMax * tick / 4d;
            output.Append($"<line x1=\"{N(left)}\" y1=\"{N(y)}\" x2=\"{N(left + width)}\" y2=\"{N(y)}\" stroke=\"#e7eaf2\"/><text x=\"{N(left - 12)}\" y=\"{N(y + 4)}\" text-anchor=\"end\" font-size=\"12\" fill=\"#74819a\">{N(value)}</text>");
        }
        output.Append($"<line x1=\"{N(left)}\" y1=\"{N(top + height)}\" x2=\"{N(left + width)}\" y2=\"{N(top + height)}\" stroke=\"#9aa6ba\"/>");
        var slot = width / Math.Max(1, points.Count);
        foreach (var (point, index) in points.Select((point, index) => (point, index)))
        {
            var barHeight = height * Math.Max(0, point.DeliveredUnits) / roundedMax;
            var barWidth = Math.Min(66, slot * .56);
            var x = left + slot * index + (slot - barWidth) / 2;
            var y = top + height - barHeight;
            output.Append($"<rect x=\"{N(x)}\" y=\"{N(y)}\" width=\"{N(barWidth)}\" height=\"{N(barHeight)}\" rx=\"8\" fill=\"url(#sales)\"/>");
            output.Append($"<text x=\"{N(x + barWidth / 2)}\" y=\"{N(top + height + 24)}\" text-anchor=\"middle\" font-size=\"12\" fill=\"#63718a\">{point.Label}</text>");
            output.Append($"<text x=\"{N(x + barWidth / 2)}\" y=\"{N(Math.Max(top + 14, y - 7))}\" text-anchor=\"middle\" font-size=\"12\" font-weight=\"700\" fill=\"#392071\">{point.DeliveredUnits:N0}</text>");
        }
        if (!report.HasSalesEvidence)
            output.Append("<text x=\"410\" y=\"101\" text-anchor=\"middle\" font-size=\"15\" fill=\"#74819a\">No delivered sales recorded in this 30-day window</text>");
        output.Append("</svg>");
        return output.ToString();
    }

    public static string ForecastRange(DemandForecastReport report)
    {
        const double left = 76, top = 28, width = 680;
        var freeStock = Math.Max(0, report.Available - report.Reserved);
        var maximum = Math.Max(1, Math.Max(report.ForecastHigh ?? 0, freeStock));
        var output = new StringBuilder("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 800 178\" role=\"img\" aria-label=\"Demand scenario range compared with free stock\">");
        for (var tick = 0; tick <= 4; tick++)
        {
            var x = left + width * tick / 4d;
            var value = maximum * tick / 4d;
            output.Append($"<line x1=\"{N(x)}\" y1=\"{N(top)}\" x2=\"{N(x)}\" y2=\"124\" stroke=\"#eceef4\"/><text x=\"{N(x)}\" y=\"149\" text-anchor=\"middle\" font-size=\"12\" fill=\"#74819a\">{N(value)}</text>");
        }
        output.Append("<text x=\"76\" y=\"18\" font-size=\"12\" font-weight=\"700\" fill=\"#63718a\">UNITS</text>");
        if (report.ForecastLow is int low && report.ForecastMidpoint is int midpoint && report.ForecastHigh is int high)
        {
            var lowX = left + width * low / maximum;
            var midX = left + width * midpoint / maximum;
            var highX = left + width * high / maximum;
            output.Append($"<line x1=\"{N(lowX)}\" y1=\"65\" x2=\"{N(highX)}\" y2=\"65\" stroke=\"#a98aff\" stroke-width=\"12\" stroke-linecap=\"round\"/><line x1=\"{N(lowX)}\" y1=\"52\" x2=\"{N(lowX)}\" y2=\"78\" stroke=\"#6f39e7\" stroke-width=\"3\"/><line x1=\"{N(highX)}\" y1=\"52\" x2=\"{N(highX)}\" y2=\"78\" stroke=\"#6f39e7\" stroke-width=\"3\"/><circle cx=\"{N(midX)}\" cy=\"65\" r=\"11\" fill=\"#5925dc\"/><text x=\"{N(lowX)}\" y=\"39\" text-anchor=\"middle\" font-size=\"12\" fill=\"#5d35b7\">{low:N0}</text><text x=\"{N(midX)}\" y=\"96\" text-anchor=\"middle\" font-size=\"12\" font-weight=\"700\" fill=\"#392071\">Midpoint {midpoint:N0}</text><text x=\"{N(highX)}\" y=\"39\" text-anchor=\"middle\" font-size=\"12\" fill=\"#5d35b7\">{high:N0}</text>");
        }
        else
        {
            output.Append("<text x=\"416\" y=\"69\" text-anchor=\"middle\" font-size=\"15\" fill=\"#74819a\">Not enough delivered sales to calculate an item-level demand range</text>");
        }
        var stockX = left + width * freeStock / maximum;
        output.Append($"<line x1=\"{N(left)}\" y1=\"119\" x2=\"{N(stockX)}\" y2=\"119\" stroke=\"#28a979\" stroke-width=\"5\" stroke-linecap=\"round\"/><circle cx=\"{N(stockX)}\" cy=\"119\" r=\"7\" fill=\"#188c66\"/><text x=\"76\" y=\"171\" font-size=\"12\" fill=\"#63718a\">Free stock now: {freeStock:N0} · Scenario range for {report.HorizonDays} days (±20%)</text></svg>");
        return output.ToString();
    }

    private static string N(double value) => value.ToString("0.##", Invariant);
}

