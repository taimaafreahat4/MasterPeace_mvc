using System.Globalization;
using System.Net;
using System.Text;
using StockMind.Models;

namespace StockMind.Services;

/// <summary>Compares recorded sales, estimated demand, and available stock in whole units.</summary>
public static class DemandForecastChartBuilder
{
    public static string Timeline(DemandForecastReport report, bool arabic = false)
    {
        string T(string en, string ar) => arabic ? ar : en;
        var free = new DemandForecastPlanning(report).FreeStock;
        var expected = report.ForecastMidpoint;
        var sales = report.SalesLast30Days;
        var maximum = Math.Max(1, Math.Max(free, Math.Max(sales ?? 0, expected ?? 0)));
        var description = T("Recorded sales, expected demand, and available stock in units.",
            "مقارنة المبيعات المسجلة والطلب المتوقع والمخزون المتوفر بالقطع.");
        var svg = new StringBuilder($"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 820 290" role="img" aria-label="{WebUtility.HtmlEncode(description)}"><desc>{WebUtility.HtmlEncode(description)}</desc>""");

        void Bar(int y, string label, int? quantity, string color, string value)
        {
            Label(svg, 32, y, label, 15, "#253754");
            Label(svg, 788, y, value, 15, color, "end");
            svg.Append($"""<rect x="32" y="{y + 12}" width="756" height="24" rx="6" fill="#eae5f3"/>""");
            if (quantity is > 0)
            {
                var width = 756d * quantity.Value / maximum;
                svg.Append($"""<rect x="32" y="{y + 12}" width="{N(width)}" height="24" rx="6" fill="{color}"/>""");
            }
        }

        Bar(24, T("Sold in the previous 30 days", "المبيعات خلال آخر 30 يوم"), sales, "#7463ac",
            sales.HasValue ? T($"{sales} units", $"{sales} قطعة") : T("Unavailable", "غير متاح"));
        Bar(100, T($"Expected demand in the next {report.HorizonDays} days", $"الطلب المتوقع خلال {report.HorizonDays} يوم"),
            expected, "#7435dc", expected.HasValue ? T($"≈ {expected} units", $"≈ {expected} قطعة") : T("Not enough sales data", "بيانات مبيعات غير كافية"));
        Bar(176, T("Available for sale today", "المتوفر للبيع اليوم"), free, "#138662",
            T($"{free} units", $"{free} قطعة"));

        var result = !expected.HasValue
            ? T("More recorded sales are needed to estimate demand.", "نحتاج بيانات مبيعات أكثر لتقدير الطلب.")
            : free >= expected.Value
                ? T($"If demand matches the estimate, {free - expected.Value} units will remain.", $"إذا تحقق التوقع سيبقى عندك {free - expected.Value} قطعة.")
                : T($"To meet expected demand, you need {expected.Value - free} more units.", $"لتغطية الطلب المتوقع تحتاج {expected.Value - free} قطعة إضافية.");
        Label(svg, 32, 252, result, 15, expected.HasValue && free >= expected.Value ? "#087453" : "#935b10");
        return svg.Append("</svg>").ToString();
    }

    private static void Label(StringBuilder svg, int x, int y, string label, int size, string color, string anchor = "start") =>
        svg.Append($"""<text x="{x}" y="{y}" text-anchor="{anchor}" font-family="Arial,sans-serif" font-weight="bold" font-size="{size}" fill="{color}">{WebUtility.HtmlEncode(label)}</text>""");

    private static string N(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
