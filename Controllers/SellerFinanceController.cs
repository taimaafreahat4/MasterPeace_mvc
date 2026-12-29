using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StockMind.Data;
using StockMind.Models;
using StockMind.Models.Database;
using StockMind.Services;

namespace StockMind.Controllers;

[Authorize(Roles = "seller")]
public sealed class SellerFinanceController(
    StockMindDb db,
    BusinessCalendar calendar) : StockController
{
    public async Task<IActionResult> Index()
    {
        var seller = await db.SellerProfiles.AsNoTracking().SingleAsync(x => x.UserId == UserId);
        var statements = await db.MonthlyFinancialStatements.AsNoTracking().Where(x => x.SellerId == seller.SellerId)
            .OrderByDescending(x => x.StatementMonth).ToListAsync();
        var currentMonth = calendar.MonthStart(DateTime.UtcNow);
        var current = await db.MarketplaceCommissionEntries.AsNoTracking().Where(x => x.SellerId == seller.SellerId
            && x.SettlementMonth == currentMonth).ToListAsync();
        var payments = await db.CommissionPaymentBatches.AsNoTracking().Where(x => x.SellerId == seller.SellerId)
            .OrderByDescending(x => x.CreatedAtUtc).Take(12).ToListAsync();
        var payable = PayableBalance(statements);
        var model = new SellerStatementsPage(seller, statements, currentMonth,
            current.Sum(x => x.NetProductSales), current.Sum(x => x.CommissionAmount), current.Sum(x => x.SellerEarnings),
            payable, payments);

        return View(model);
    }

    public async Task<IActionResult> Statement(long id)
    {
        var sellerId = await db.SellerProfiles.Where(x => x.UserId == UserId).Select(x => (long?)x.SellerId).SingleAsync();
        var statement = await db.MonthlyFinancialStatements.AsNoTracking()
            .SingleOrDefaultAsync(x => x.StatementId == id && x.SellerId == sellerId);
        if (statement is null) return NotFound();
        var entries = await db.MarketplaceCommissionEntries.AsNoTracking().Where(x => x.SellerId == sellerId
            && x.SettlementMonth == statement.StatementMonth).OrderBy(x => x.EligibilityAt).ToListAsync();
        var receipts = await db.SettlementReceipts.AsNoTracking().Where(x => x.StatementId == id && x.ReceiptStatus == "Confirmed")
            .OrderByDescending(x => x.RecordedAt).ToListAsync();
        return View(new StatementDetail(statement, entries, receipts));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult PreparePayPalPayment() => StatusCode(410, new { error = "Commission is retained by the platform. Sellers receive monthly payouts instead." });

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult CapturePayPalPayment() => StatusCode(410, new { error = "Seller commission checkout is closed. Check your monthly payouts." });

    private static decimal PayableBalance(IEnumerable<MonthlyFinancialStatement> statements) => 0m;
}
