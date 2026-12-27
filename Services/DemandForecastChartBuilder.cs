using System.Globalization;
using System.Net;
using System.Text;
using StockMind.Models;

namespace StockMind.Services;

/// <summary>Compares recorded sales, estimated demand, and available stock in whole units.</summary>
public static class DemandForecastChartBuilder
{
    /// <summary>Twelve independent monthly totals from the same statistical forecast used by the page.</summary>
    public static string ForecastTimeline(DemandForecastReport report, bool arabic = false)
    {
        var months = report.Statistics?.Next12Months;
        if (months is null || months.Count != 12) return "";
        var culture = CultureInfo.GetCultureInfo(arabic ? "ar-JO" : "en-US");
        var ceiling = Math.Max(4, (int)(Math.Ceiling(months.Max(m => m.Expected) / 4d) * 4));
        const double left = 65, right = 1160, top = 42, bottom = 264;
        double X(int i) => left + (right - left) * i / 11;
        double Y(int units) => bottom - (bottom - top) * units / ceiling;
        var description = arabic ? "توقع القطع المباعة خلال الأشهر الاثني عشر القادمة" : "Estimated units sold in each of the next twelve full calendar months";
        var svg = new StringBuilder($"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1225 350" role="img" aria-label="{WebUtility.HtmlEncode(description)}"><desc>{WebUtility.HtmlEncode(description)}</desc>""");
        for (var tick = 0; tick <= 4; tick++)
        {
            var units = ceiling * tick / 4;
            var y = Y(units);
            svg.Append($"""<line x1="{N(left - 12)}" x2="{N(right + 16)}" y1="{N(y)}" y2="{N(y)}" stroke="#dde3f1"/>""");
            Label(svg, 43, (int)y + 5, units.ToString("N0", culture), 14, "#6b7d9f", "end");
        }
        var path = string.Join(" ", months.Select((m, i) => $"{(i == 0 ? "M" : "L")} {N(X(i))} {N(Y(m.Expected))}"));
        svg.Append($"""<path d="{path}" fill="none" stroke="#7435dc" stroke-width="3.5" stroke-linecap="round" stroke-linejoin="round"/>""");
        for (var i = 0; i < months.Count; i++)
        {
            var month = months[i];
            var title = month.MonthStart.ToString("MMMM yyyy", culture) + (arabic ? " · المتوقع بيع " : " · Expected sales: ")
                + month.Expected.ToString("N0", culture) + (arabic ? " قطعة" : " units");
            svg.Append($"""<circle class="df-plot-point" data-month="{month.MonthStart:yyyy-MM}" data-units="{month.Expected}" cx="{N(X(i))}" cy="{N(Y(month.Expected))}" r="5.5" fill="#7435dc" stroke="white" stroke-width="2.5" tabindex="0" role="img" aria-label="{WebUtility.HtmlEncode(title)}"><title>{WebUtility.HtmlEncode(title)}</title></circle>""");
            Label(svg, (int)X(i), (int)Y(month.Expected) - 14, month.Expected.ToString("N0", culture), 13, "#6c31d5", "middle");
            Label(svg, (int)X(i), 299, month.MonthStart.ToString("MMM", culture), 13, "#6b7d9f", "middle");
            Label(svg, (int)X(i), 322, month.MonthStart.Year.ToString(culture), 12, "#6b7d9f", "middle");
        }
        Label(svg, 610, 346, arabic ? "الشهر" : "Month", 15, "#6b7d9f", "middle");
        return svg.Append("</svg>").ToString();
    }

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
