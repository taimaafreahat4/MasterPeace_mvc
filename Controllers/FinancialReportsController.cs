using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StockMind.Data;
using StockMind.Models;

namespace StockMind.Controllers;

[Authorize(Roles = "admin")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class FinancialReportsController(StockMindDb db, BusinessCalendar calendar) : Controller
{
    public async Task<IActionResult> Index(string? month, string? type, CancellationToken cancellationToken, bool pdf = false, string? q = null)
    {
        var report = await Build(month, type, cancellationToken);
        var start = report.Month == "all" ? new DateTime(2000, 1, 1) : DateTime.ParseExact(report.Month, "yyyy-MM", CultureInfo.InvariantCulture);
        var end = report.Month == "all" ? calendar.MonthStart(DateTime.UtcNow).AddMonths(1) : start.AddMonths(1);
        var from = calendar.ToUtc(start); var until = calendar.ToUtc(end);
        ViewBag.MarketplaceFunds = await db.Payments.AsNoTracking().Where(p => p.OrderId != null
            && p.SubscriptionId == null && p.PaymentMethod == "paypal" && p.PaymentStatus == "paid"
            && p.ProviderReference != null && p.Currency == "JOD" && p.PaidAt >= from && p.PaidAt < until)
            .SumAsync(p => (decimal?)p.Amount, cancellationToken) ?? 0m;
        if (pdf) return File(StockMind.Services.AdminReportPdf.Financial(report, (decimal)ViewBag.MarketplaceFunds, q), "application/pdf", $"stockmind-finance-{report.Month}-{report.Type}.pdf");
        return View(report);
    }

    [HttpGet]
    public async Task<IActionResult> Export(string? month, string? type, CancellationToken cancellationToken)
    {
        var report = await Build(month, type, cancellationToken);
        var csv = new StringBuilder("Date,Type,Seller,Description,Reference,Currency,Amount\r\n");
        foreach (var p in report.VisiblePayments)
            csv.AppendJoin(',', Cell(p.PaidAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)),
                Cell(p.Type), Cell(p.Store), Cell(p.Description), Cell(p.Reference), Cell(p.Currency),
                p.Amount.ToString("0.00", CultureInfo.InvariantCulture)).Append("\r\n");
        return File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray(),
            "text/csv; charset=utf-8", $"stockmind-financial-report-{report.Month}.csv");
    }

    private async Task<FinancialReportPage> Build(string? month, string? type, CancellationToken ct)
    {
        var current = calendar.MonthStart(DateTime.UtcNow);
        var allTime = month == "all";
        var selected = DateTime.TryParseExact(month, "yyyy-MM", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var parsed) && parsed.Year is >= 2000 and <= 9998 ? parsed : current;
        var start = allTime ? new DateTime(2000, 1, 1) : selected;
        var end = allTime ? current.AddMonths(1) : selected.AddMonths(1);
        var fromUtc = calendar.ToUtc(start);
        var untilUtc = calendar.ToUtc(end);
        var subscriptionRows = await db.Payments.AsNoTracking()
            .Where(p => p.SubscriptionId != null && p.PaymentStatus == "paid" && p.PaymentMethod != "demo"
                && p.Amount > 0 && p.PaidAt >= fromUtc && p.PaidAt < untilUtc)
            .Select(p => new { p.PaymentId, p.PaidAt, p.Amount, p.Currency, p.ProviderReference,
                p.Subscription!.SellerId, p.Subscription.Seller.StoreName, p.Subscription.Plan.PlanName })
            .ToListAsync(ct);
        // Receipts are the allocation of captured payments to statements. Count these once,
        // rather than adding CommissionPaymentBatches on top of the same receipts.
        var receiptRows = await (from r in db.SettlementReceipts.AsNoTracking()
            join s in db.MonthlyFinancialStatements.AsNoTracking() on r.StatementId equals s.StatementId
            where r.ReceiptStatus == "Confirmed" && (r.ConfirmedAt ?? r.RecordedAt) >= fromUtc
                && (r.ConfirmedAt ?? r.RecordedAt) < untilUtc
            select new { r.SettlementReceiptId, r.StatementId, PaidAt = r.ConfirmedAt ?? r.RecordedAt,
                r.Amount, r.Currency, r.ExternalReference, s.SellerId, s.StoreNameSnapshot, s.StatementMonth })
            .ToListAsync(ct);
        var payments = subscriptionRows.Select(p => new PlatformPaymentRow(calendar.ToLocal(p.PaidAt!.Value),
            "subscription", p.SellerId, p.StoreName, p.PlanName,
            p.ProviderReference ?? $"Payment #{p.PaymentId}", p.Amount, p.Currency.Trim().ToUpperInvariant(),
            $"/Admin/Subscriptions"))
            .Concat(receiptRows.Select(r => new PlatformPaymentRow(calendar.ToLocal(r.PaidAt), "commission",
                r.SellerId, r.StoreNameSnapshot, r.StatementMonth.ToString("MMMM yyyy", CultureInfo.InvariantCulture) + " commission",
                r.ExternalReference ?? $"Receipt #{r.SettlementReceiptId}", r.Amount, r.Currency.Trim().ToUpperInvariant(),
                $"/StoreReports/Statement/{r.StatementId}")))
            .OrderByDescending(p => p.PaidAt).ToList();
        var statements = await db.MonthlyFinancialStatements.AsNoTracking()
            .Where(s => s.StatementMonth >= start && s.StatementMonth < end && s.Currency == "JOD")
            .OrderByDescending(s => s.StatementMonth).ThenBy(s => s.StoreNameSnapshot)
            .Select(s => new MonthlyCommissionRow(s.StatementId, s.SellerId, s.StoreNameSnapshot,
                s.StatementMonth, s.QuantitySold, s.NetProductSales, s.CommissionAmount, s.SettledAmount,
                s.OutstandingAmount, s.FinalizedAt != null)).ToListAsync(ct);
        var outstanding = await db.MonthlyFinancialStatements.AsNoTracking()
            .Where(s => s.FinalizedAt != null && s.OutstandingAmount > 0 && s.Currency == "JOD")
            .SumAsync(s => (decimal?)s.OutstandingAmount, ct) ?? 0;
        return new FinancialReportPage(allTime ? "all" : selected.ToString("yyyy-MM", CultureInfo.InvariantCulture),
            allTime ? "All time" : selected.ToString("MMMM yyyy", CultureInfo.InvariantCulture),
            type is "subscription" or "commission" ? type : "all", payments, statements, outstanding);
    }

    private static string Cell(string value)
    {
        if (value.TrimStart().StartsWith('=') || value.TrimStart().StartsWith('+')
            || value.TrimStart().StartsWith('-') || value.TrimStart().StartsWith('@')) value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
