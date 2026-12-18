using System.Globalization;
using System.Text;
using StockMind.Models;

namespace StockMind.Services;

/// <summary>Builds the same observed-and-estimated timeline for the seller page and PDF.</summary>
public static class DemandForecastChartBuilder
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public static string Timeline(DemandForecastReport report, bool arabic = false)
    {
        const double left = 63, right = 761, top = 31, bottom = 206;
        var daysBack = Math.Max(1d, (report.RefreshedAtUtc - report.WindowStartUtc).TotalDays);
        var history = report.SalesHistory.Select(point =>
        {
            var days = Math.Max(1d, (point.EndUtc - point.StartUtc).TotalDays);
            var age = (point.StartUtc - report.RefreshedAtUtc).TotalDays + days / 2;
            return (Days: age, Rate: point.DeliveredUnits / days, DaysInBucket: days);
        }).ToArray();

        var forecastDays = Math.Max(1, report.HorizonDays);
        var low = (double)(report.ForecastLow ?? 0) / forecastDays;
        var expected = (double)(report.ForecastMidpoint ?? 0) / forecastDays;
        var high = (double)(report.ForecastHigh ?? 0) / forecastDays;
        var peak = history.Select(point => point.Rate).Append(high).Max();
        if (peak <= 0) peak = 1;
        var magnitude = Math.Pow(10, Math.Floor(Math.Log10(peak / 4)));
        var step = Math.Ceiling(peak / 4 / magnitude) * magnitude;
        double X(double day) => left + (right - left) * (day + daysBack) / (forecastDays + daysBack);
        double Y(double rate) => bottom - (bottom - top) * rate / (step * 4);
        var today = X(0);
        var output = new StringBuilder("""
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 800 254" role="img" aria-label="Average daily delivered units and future demand scenario">
            """);
        output.Append($"""<rect x="{N(today)}" y="{N(top)}" width="{N(right - today)}" height="{N(bottom - top)}" fill="#f6f1ff"/>""");
        for (var tick = 0; tick <= 4; tick++)
        {
            var y = Y(step * tick);
            output.Append($"""<line x1="{N(left)}" x2="{N(right)}" y1="{N(y)}" y2="{N(y)}" stroke="#e7e1f0"/>""");
            Label(output, left - 9, y + 4, N(step * tick), "end", 12);
        }
        Label(output, left, 18, arabic ? "وحدات يومياً" : "Units per day", "start", 12);
        output.Append($"""<line x1="{N(today)}" x2="{N(today)}" y1="{N(top)}" y2="{N(bottom)}" stroke="#8f79b5" stroke-dasharray="4 4"/>""");
        Label(output, left, 228, arabic ? $"قبل {Math.Round(daysBack):0} يوم" : $"{Math.Round(daysBack):0} days ago", "start", 12);
        Label(output, today, 228, arabic ? "اليوم" : "Today", "middle", 12);
        Label(output, right, 228, arabic ? $"+{report.HorizonDays} يوم" : $"+{report.HorizonDays} days", "end", 12);

        if (history.Length > 0)
        {
            foreach (var point in history)
            {
                var width = (right - left) * point.DaysInBucket / (forecastDays + daysBack) * .65;
                output.Append($"""<rect x="{N(X(point.Days) - width / 2)}" y="{N(Y(point.Rate))}" width="{N(width)}" height="{N(Math.Max(0, bottom - Y(point.Rate)))}" rx="3" fill="#bba5f5"/>""");
            }
        }
        if (report.ForecastMidpoint.HasValue)
        {
            output.Append($"""<rect x="{N(today)}" y="{N(Y(high))}" width="{N(right - today)}" height="{N(Math.Max(0, Y(low) - Y(high)))}" fill="#dacbfa"/>""");
            output.Append($"""<line x1="{N(today)}" x2="{N(right)}" y1="{N(Y(expected))}" y2="{N(Y(expected))}" stroke="#7d43e0" stroke-width="3" stroke-dasharray="8 5"/>""");
        }
        else
        {
            Label(output, (right + today) / 2, (top + bottom) / 2, arabic ? "لا يوجد تقدير" : "No estimate", "middle", 12);
        }
        output.Append("</svg>");
        return output.ToString();
    }

    private static void Label(StringBuilder svg, double x, double y, string label, string anchor, int size) =>
        svg.Append($"""<text x="{N(x)}" y="{N(y)}" text-anchor="{anchor}" font-family="Lato,Arial,sans-serif" font-size="{size}" fill="#536381">{label}</text>""");

    private static string N(double value) => value.ToString("0.##", Invariant);
}
