using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StockMind.Data;
using StockMind.Models;
using StockMind.Models.Database;

namespace StockMind.Controllers;

[Authorize(Roles = "admin")]
public sealed class StoreReportsController(StockMindDb db, BusinessCalendar calendar, CommissionAccountingService accounting) : StockController
{
    public async Task<IActionResult> Index(DateTime? from, DateTime? to, string? orderStatus)
    {
        var filters = Resolve(from, to, orderStatus);
        return View(await BuildReportAsync(filters));
    }

    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Snapshot(DateTime? from, DateTime? to, string? orderStatus)
    {
        var filters = Resolve(from, to, orderStatus);
        var report = await BuildReportAsync(filters);
        return Json(new { updatedAtUtc = DateTime.UtcNow, report });
    }

    private async Task<StoreReportsPage> BuildReportAsync(StoreReportFilters filters)
    {
        var (fromUtc, untilUtc) = UtcBounds(filters);
        var sellers = await db.SellerProfiles.AsNoTracking().Include(s => s.User).OrderBy(s => s.StoreName).ToListAsync();
        var inventory = await db.Products.AsNoTracking().Where(p => p.Status != "archived")
            .GroupBy(p => p.SellerId).Select(g => new { SellerId = g.Key, Count = g.Count(), Units = g.Sum(p => p.Inventory == null ? 0 : p.Inventory.AvailableQuantity) })
            .ToDictionaryAsync(x => x.SellerId);
        var entries = await FilteredEntries(fromUtc, untilUtc, filters.OrderStatus).ToListAsync();
        var receipts = await StatementBalances(fromUtc, untilUtc);
        var subscriptions = await SubscriptionRevenue(fromUtc, untilUtc);
        var salesBySeller = entries.GroupBy(e => e.SellerId).ToDictionary(g => g.Key, g => new
        {
            Sold = g.Sum(e => e.Quantity), Orders = g.Where(e => e.OrderId.HasValue).Select(e => e.OrderId!.Value).Distinct().Count(),
            Gross = g.Sum(e => e.GrossProductSales), Net = g.Sum(e => e.NetProductSales),
            Commission = g.Sum(e => e.CommissionAmount), Earnings = g.Sum(e => e.SellerEarnings),
            Last = g.Max(e => (DateTime?)e.EligibilityAt)
        });
        var rows = sellers.Select(s =>
        {
            salesBySeller.TryGetValue(s.SellerId, out var sales);
            inventory.TryGetValue(s.SellerId, out var stock);
            return new StoreReportRow(s.SellerId, s.StoreName, s.User.FullName, s.User.Email,
                s.VerificationStatus, s.CreatedAt, stock?.Count ?? 0, stock?.Units ?? 0,
                sales?.Sold ?? 0, sales?.Orders ?? 0, sales?.Gross ?? 0, sales?.Net ?? 0,
                sales?.Commission ?? 0, sales?.Earnings ?? 0, receipts.GetValueOrDefault(s.SellerId),
                subscriptions.GetValueOrDefault(s.SellerId), sales?.Last);
        }).ToList();
        var monthly = await MonthlySeries(fromUtc, untilUtc, filters.OrderStatus);
        var page = new StoreReportsPage(filters, rows, rows.Count,
            rows.Count(x => x.VerificationStatus == "approved"), rows.Count(x => x.VerificationStatus == "pending"),
            rows.Sum(x => x.ProductCount), rows.Sum(x => x.AvailableUnits), rows.Sum(x => x.SoldUnits),
            rows.Sum(x => x.PaidOrders), rows.Sum(x => x.NetProductSales), rows.Sum(x => x.Commission),
            rows.Sum(x => x.AiSubscriptionRevenue), monthly);
        return page;
    }

    public async Task<IActionResult> Store(long id, DateTime? from, DateTime? to, string? orderStatus)
    {
        var store = await db.SellerProfiles.AsNoTracking().Include(s => s.User)
            .SingleOrDefaultAsync(s => s.SellerId == id);
        if (store is null) return NotFound();
        var filters = Resolve(from, to, orderStatus);
        var (fromUtc, untilUtc) = UtcBounds(filters);
        var entries = await FilteredEntries(fromUtc, untilUtc, filters.OrderStatus)
            .Where(e => e.SellerId == id).OrderByDescending(e => e.EligibilityAt).ToListAsync();
        var statementFrom = new DateTime(filters.From.Year, filters.From.Month, 1);
        var statementUntil = new DateTime(filters.To.Year, filters.To.Month, 1).AddMonths(1);
        var statements = await db.MonthlyFinancialStatements.AsNoTracking().Where(s => s.SellerId == id
            && s.StatementMonth >= statementFrom && s.StatementMonth < statementUntil)
            .OrderByDescending(s => s.StatementMonth).ToListAsync();
        var statementIds = statements.Select(s => s.StatementId).ToArray();
        var settlementRows = await db.SettlementReceipts.AsNoTracking().Where(r => statementIds.Contains(r.StatementId))
            .OrderByDescending(r => r.RecordedAt).ToListAsync();
        var productIds = entries.Where(e => e.ProductId != null).Select(e => e.ProductId!.Value).Distinct().ToArray();
        var products = await db.Products.AsNoTracking().Where(p => productIds.Contains(p.ProductId))
            .Include(p => p.Category).Include(p => p.Inventory).Include(p => p.ProductImages.Where(i => i.IsPrimary))
            .ToDictionaryAsync(p => p.ProductId);
        var productPerformance = entries.Where(e => e.ProductId != null).GroupBy(e => e.ProductId!.Value)
            .Select(g =>
            {
                products.TryGetValue(g.Key, out var product);
                return new StoreProductPerformance(g.Key, g.First().ProductNameSnapshot ?? product?.ProductName ?? "Product",
                    product?.Category.CategoryName ?? "—", product?.ProductImages.FirstOrDefault()?.ImageUrl,
                    product?.Inventory?.AvailableQuantity ?? 0, g.Sum(x => x.Quantity), g.Sum(x => x.GrossProductSales),
                    g.Sum(x => x.CommissionAmount), g.Sum(x => x.SellerEarnings));
            }).OrderByDescending(p => p.GrossSales).ToList();
        var orderIds = entries.Where(e => e.OrderId != null).Select(e => e.OrderId!.Value).Distinct().ToArray();
        var orderRows = await db.Orders.AsNoTracking().Where(o => orderIds.Contains(o.OrderId)).Include(o => o.Buyer)
            .ToDictionaryAsync(o => o.OrderId);
        var orderPerformance = entries.Where(e => e.OrderId != null).GroupBy(e => e.OrderId!.Value)
            .Where(g => orderRows.ContainsKey(g.Key)).Select(g =>
            {
                var order = orderRows[g.Key];
                var paymentStatus = g.Any(x => x.PaymentStatusSnapshot == "paid") ? "paid" : "unverified";
                return new StoreOrderPerformance(order.OrderId, order.OrderNumber,
                    g.Max(x => x.EligibilityAt), order.Buyer?.FullName ?? order.ShippingName,
                    order.OrderStatus, paymentStatus,
                    string.Join(", ", g.Select(x => $"{x.ProductNameSnapshot} × {Math.Abs(x.Quantity)}")),
                    g.Sum(x => x.Quantity), g.Sum(x => x.GrossProductSales),
                    g.Sum(x => x.CommissionAmount), g.Sum(x => x.SellerEarnings));
            }).OrderByDescending(o => o.PaidAt).ToList();
        var sales = entries.Sum(x => x.NetProductSales);
        var commission = entries.Sum(x => x.CommissionAmount);
        var available = await db.Products.AsNoTracking().Where(p => p.SellerId == id && p.Status != "archived")
            .SumAsync(p => (int?)p.Inventory!.AvailableQuantity) ?? 0;
        var productCount = await db.Products.CountAsync(p => p.SellerId == id && p.Status != "archived");
        var aiRevenue = await db.Payments.AsNoTracking().Where(p => p.SubscriptionId != null
            && p.Subscription!.SellerId == id && p.PaymentStatus == "paid" && p.PaymentMethod != "demo"
            && p.Amount > 0 && p.PaidAt >= fromUtc && p.PaidAt < untilUtc).SumAsync(p => (decimal?)p.Amount) ?? 0;
        var monthly = await MonthlySeries(fromUtc, untilUtc, filters.OrderStatus, id);
        var model = new StoreReportsDetail(store, filters, available, productCount, entries.Sum(x => x.Quantity),
            entries.Where(x => x.OrderId != null).Select(x => x.OrderId!.Value).Distinct().Count(),
            entries.Sum(x => x.GrossProductSales), sales, commission, entries.Sum(x => x.SellerEarnings),
            statements.Sum(x => x.OutstandingAmount), aiRevenue, productPerformance, orderPerformance,
            entries, statements, settlementRows, monthly);
        return View("Store", model);
    }

    public async Task<IActionResult> Statement(long id)
    {
        var statement = await db.MonthlyFinancialStatements.AsNoTracking().SingleOrDefaultAsync(x => x.StatementId == id);
        if (statement is null) return NotFound();
        var entries = await db.MarketplaceCommissionEntries.AsNoTracking().Where(x => x.StatementId == id
            || x.SellerId == statement.SellerId && x.SettlementMonth == statement.StatementMonth)
            .OrderBy(x => x.EligibilityAt).ToListAsync();
        var receipts = await db.SettlementReceipts.AsNoTracking().Where(x => x.StatementId == id)
            .OrderByDescending(x => x.RecordedAt).ToListAsync();
        return View("Statement", new StatementDetail(statement, entries, receipts));
    }

    [HttpPost]
    public async Task<IActionResult> Finalize(long id)
    {
        var success = await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var transaction = await Commerce.Lock(db);
            var statement = await db.MonthlyFinancialStatements.SingleOrDefaultAsync(x => x.StatementId == id);
            if (statement is null) return false;
            if (statement.FinalizedAt is null)
            {
                await accounting.RefreshStatementAsync(statement.SellerId, statement.StatementMonth);
                var entries = db.MarketplaceCommissionEntries.Where(x => x.SellerId == statement.SellerId
                    && x.SettlementMonth == statement.StatementMonth);
                statement.EligibleOrderCount = await entries.Where(x => x.OrderId != null).Select(x => x.OrderId).Distinct().CountAsync();
                statement.QuantitySold = await entries.SumAsync(x => (int?)x.Quantity) ?? 0;
                statement.GrossProductSales = await entries.SumAsync(x => (decimal?)x.GrossProductSales) ?? 0;
                statement.DiscountAmount = await entries.SumAsync(x => (decimal?)x.DiscountAmount) ?? 0;
                statement.RefundAmount = await entries.SumAsync(x => (decimal?)x.RefundAmount) ?? 0;
                statement.NetProductSales = await entries.SumAsync(x => (decimal?)x.NetProductSales) ?? 0;
                statement.CommissionAmount = await entries.SumAsync(x => (decimal?)x.CommissionAmount) ?? 0;
                statement.SellerEarnings = await entries.SumAsync(x => (decimal?)x.SellerEarnings) ?? 0;
                statement.SettledAmount = await db.SettlementReceipts.Where(x => x.StatementId == id && x.ReceiptStatus == "Confirmed")
                    .SumAsync(x => (decimal?)x.Amount) ?? 0;
                statement.OutstandingAmount = statement.CommissionAmount - statement.SettledAmount;
                statement.FinalizedAt = DateTime.UtcNow;
                statement.StatementStatus = statement.OutstandingAmount > 0 ? "Awaiting Settlement"
                    : statement.OutstandingAmount < 0 ? "Adjusted" : "Finalized";
                db.AuditLogs.Add(new() { ActorUserId = UserId, EntityName = "MonthlyFinancialStatements",
                    EntityId = id.ToString(CultureInfo.InvariantCulture), ActionName = "finalized" });
                await db.SaveChangesAsync();
            }
            await transaction.CommitAsync();
            return true;
        });
        return success ? RedirectToAction(nameof(Statement), new { id }) : NotFound();
    }

    [HttpPost]
    public async Task<IActionResult> RecordSettlement(long id, decimal amount, string paymentMethod, string? reference, string? notes)
    {
        if (amount <= 0 || paymentMethod.Length > 40 || reference?.Length > 180 || notes?.Length > 1000) return BadRequest();
        await using var transaction = await Commerce.Lock(db);
        var statement = await db.MonthlyFinancialStatements.SingleOrDefaultAsync(x => x.StatementId == id);
        if (statement is null) return NotFound();
        if (statement.FinalizedAt is null) return BadRequest("Finalize the statement before confirming a settlement.");
        var confirmed = await db.SettlementReceipts.Where(x => x.StatementId == id && x.ReceiptStatus == "Confirmed")
            .SumAsync(x => (decimal?)x.Amount) ?? 0;
        if (amount > statement.CommissionAmount - confirmed) return BadRequest("Settlement exceeds the outstanding commission.");
        var now = DateTime.UtcNow;
        db.SettlementReceipts.Add(new() { StatementId = id, Amount = amount, PaymentMethod = paymentMethod.Trim(),
            ExternalReference = reference?.Trim(), Notes = notes?.Trim(), ReceiptStatus = "Confirmed",
            RecordedByUserId = UserId, RecordedAt = now, ConfirmedByUserId = UserId, ConfirmedAt = now });
        statement.SettledAmount = confirmed + amount;
        statement.OutstandingAmount = statement.CommissionAmount - statement.SettledAmount;
        statement.LastSettlementAt = now;
        statement.StatementStatus = statement.OutstandingAmount == 0 ? "Settled"
            : statement.OutstandingAmount < 0 ? "Adjusted" : "Awaiting Settlement";
        db.AuditLogs.Add(new() { ActorUserId = UserId, EntityName = "MonthlyFinancialStatements",
            EntityId = id.ToString(CultureInfo.InvariantCulture), ActionName = "settlement-confirmed" });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return RedirectToAction(nameof(Statement), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> RecordRefund(long entryId, decimal amount, int quantity, Guid requestId)
    {
        if (amount <= 0 || amount > 99999999.99m || quantity < 0 || quantity > 100000 || requestId == Guid.Empty) return BadRequest();
        await using var transaction = await Commerce.Lock(db);
        var idempotencyKey = $"refund:{entryId}:{requestId:N}";
        if (await db.MarketplaceCommissionEntries.AnyAsync(x => x.IdempotencyKey == idempotencyKey))
        {
            var existing = await db.MarketplaceCommissionEntries.Where(x => x.IdempotencyKey == idempotencyKey)
                .Select(x => new { x.SellerId, x.SettlementMonth }).SingleAsync();
            var existingStatement = await db.MonthlyFinancialStatements.Where(x => x.SellerId == existing.SellerId && x.StatementMonth == existing.SettlementMonth)
                .Select(x => (long?)x.StatementId).FirstOrDefaultAsync();
            await transaction.CommitAsync();
            return existingStatement is long sid ? RedirectToAction(nameof(Statement), new { id = sid }) : RedirectToAction(nameof(Index));
        }
        var sale = await db.MarketplaceCommissionEntries.SingleOrDefaultAsync(x => x.CommissionEntryId == entryId
            && (x.EntryType == "Sale" || x.EntryType == "Adjustment") && x.PaymentStatusSnapshot == "paid" && x.OrderId != null);
        if (sale is null) return NotFound();
        var refunded = await db.MarketplaceCommissionEntries.Where(x => x.RelatedEntryId == sale.CommissionEntryId && x.EntryType == "Refund")
            .SumAsync(x => (decimal?)x.RefundAmount) ?? 0;
        var returnedQuantity = await db.MarketplaceCommissionEntries.Where(x => x.RelatedEntryId == sale.CommissionEntryId && x.EntryType == "Refund")
            .SumAsync(x => (int?)x.Quantity) ?? 0;
        var availableRefund = Math.Max(0, sale.NetProductSales - refunded);
        var availableQuantity = Math.Max(0, sale.Quantity + returnedQuantity);
        if (amount > availableRefund || quantity > availableQuantity) return BadRequest("The refund exceeds the remaining amount or units for this order item.");

        var now = DateTime.UtcNow;
        var month = calendar.MonthStart(now);
        while (await db.MonthlyFinancialStatements.AnyAsync(x => x.SellerId == sale.SellerId
            && x.StatementMonth == month && x.FinalizedAt != null)) month = month.AddMonths(1);
        var reversalCommission = Math.Round(amount * 0.30m, 2, MidpointRounding.AwayFromZero);
        var entry = new MarketplaceCommissionEntry
        {
            SellerId = sale.SellerId, OrderId = sale.OrderId, OrderItemId = sale.OrderItemId,
            ProductId = sale.ProductId, SourcePaymentId = sale.SourcePaymentId, RelatedEntryId = sale.CommissionEntryId,
            EntryType = "Refund", IdempotencyKey = idempotencyKey, StoreNameSnapshot = sale.StoreNameSnapshot,
            ProductNameSnapshot = sale.ProductNameSnapshot, Currency = sale.Currency, Quantity = -quantity,
            UnitPrice = sale.UnitPrice, GrossProductSales = 0, DiscountAmount = 0, RefundAmount = amount,
            NetProductSales = -amount, CommissionRate = 0.30m, CommissionAmount = -reversalCommission,
            SellerEarnings = -(amount - reversalCommission), PaymentStatusSnapshot = "paid", TransactionAt = now,
            EligibilityAt = now, SettlementMonth = month, CreatedAt = now, CreatedByUserId = UserId
        };
        db.MarketplaceCommissionEntries.Add(entry);
        await db.SaveChangesAsync();
        await accounting.RefreshStatementAsync(sale.SellerId, month);
        db.AuditLogs.Add(new() { ActorUserId = UserId, EntityName = "MarketplaceCommissionEntries",
            EntityId = entry.CommissionEntryId.ToString(CultureInfo.InvariantCulture), ActionName = "refund-adjustment-recorded" });
        await db.SaveChangesAsync();
        var statementId = await db.MonthlyFinancialStatements.Where(x => x.SellerId == sale.SellerId && x.StatementMonth == month)
            .Select(x => x.StatementId).SingleAsync();
        await transaction.CommitAsync();
        return RedirectToAction(nameof(Statement), new { id = statementId });
    }

    public async Task<IActionResult> Export(DateTime? from, DateTime? to, string? orderStatus)
    {
        var filters = Resolve(from, to, orderStatus);
        var (fromUtc, untilUtc) = UtcBounds(filters);
        var rows = await db.MarketplaceCommissionEntries.AsNoTracking().Where(x => x.EligibilityAt >= fromUtc
            && x.EligibilityAt < untilUtc && (string.IsNullOrEmpty(filters.OrderStatus) || x.OrderId != null
                && db.Orders.Any(o => o.OrderId == x.OrderId && o.OrderStatus == filters.OrderStatus)))
            .OrderBy(x => x.StoreNameSnapshot).ThenBy(x => x.EligibilityAt).ToListAsync();
        var sb = new StringBuilder("Store,Product,Order,Date,Units,Net Product Sales (JOD),Commission (JOD),Seller Earnings (JOD)\r\n");
        foreach (var entry in rows)
            sb.AppendJoin(',', Csv(entry.StoreNameSnapshot), Csv(entry.ProductNameSnapshot ?? ""), Csv(entry.OrderId?.ToString(CultureInfo.InvariantCulture) ?? ""),
                Csv(calendar.ToLocal(entry.EligibilityAt).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)),
                entry.Quantity.ToString(CultureInfo.InvariantCulture), entry.NetProductSales.ToString("0.00", CultureInfo.InvariantCulture),
                entry.CommissionAmount.ToString("0.00", CultureInfo.InvariantCulture), entry.SellerEarnings.ToString("0.00", CultureInfo.InvariantCulture)).Append("\r\n");
        return File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray(), "text/csv; charset=utf-8", "stock-mind-store-reports.csv");
    }

    private IQueryable<MarketplaceCommissionEntry> FilteredEntries(DateTime fromUtc, DateTime untilUtc, string? status)
        => db.MarketplaceCommissionEntries.AsNoTracking().Where(e => e.EligibilityAt >= fromUtc && e.EligibilityAt < untilUtc
            && (string.IsNullOrEmpty(status) || e.OrderId != null && db.Orders.Any(o => o.OrderId == e.OrderId && o.OrderStatus == status)));

    private async Task<Dictionary<long, decimal>> StatementBalances(DateTime fromUtc, DateTime untilUtc)
    {
        var from = calendar.MonthStart(fromUtc);
        var until = calendar.MonthStart(untilUtc.AddTicks(-1)).AddMonths(1);
        return await db.MonthlyFinancialStatements.AsNoTracking().Where(s => s.StatementMonth >= from && s.StatementMonth < until)
            .GroupBy(s => s.SellerId).Select(g => new { SellerId = g.Key, Amount = g.Sum(x => x.OutstandingAmount) })
            .ToDictionaryAsync(x => x.SellerId, x => x.Amount);
    }

    private async Task<Dictionary<long, decimal>> SubscriptionRevenue(DateTime fromUtc, DateTime untilUtc)
        => await db.Payments.AsNoTracking().Where(p => p.SubscriptionId != null && p.Subscription!.SellerId > 0
            && p.PaymentStatus == "paid" && p.PaymentMethod != "demo" && p.Amount > 0
            && p.PaidAt >= fromUtc && p.PaidAt < untilUtc)
            .GroupBy(p => p.Subscription!.SellerId).Select(g => new { SellerId = g.Key, Amount = g.Sum(x => x.Amount) })
            .ToDictionaryAsync(x => x.SellerId, x => x.Amount);

    private async Task<IReadOnlyList<MonthlyRevenuePoint>> MonthlySeries(DateTime fromUtc, DateTime untilUtc,
        string? status, long? sellerId = null)
    {
        var entries = await FilteredEntries(fromUtc, untilUtc, status).Where(e => sellerId == null || e.SellerId == sellerId)
            .Select(e => new { e.EligibilityAt, e.NetProductSales, e.CommissionAmount }).ToListAsync();
        var subscriptions = await db.Payments.AsNoTracking().Where(p => p.SubscriptionId != null
            && (sellerId == null || p.Subscription!.SellerId == sellerId) && p.PaymentStatus == "paid"
            && p.PaymentMethod != "demo" && p.Amount > 0 && p.PaidAt >= fromUtc && p.PaidAt < untilUtc)
            .Select(p => new { Date = p.PaidAt!.Value, p.Amount }).ToListAsync();
        var buckets = new Dictionary<DateTime, (decimal Sales, decimal Commission, decimal Subscriptions)>();
        foreach (var entry in entries)
        {
            var local = calendar.ToLocal(entry.EligibilityAt);
            var key = new DateTime(local.Year, local.Month, 1);
            var current = buckets.GetValueOrDefault(key);
            buckets[key] = (current.Sales + entry.NetProductSales, current.Commission + entry.CommissionAmount, current.Subscriptions);
        }
        foreach (var payment in subscriptions)
        {
            var local = calendar.ToLocal(payment.Date);
            var key = new DateTime(local.Year, local.Month, 1);
            var current = buckets.GetValueOrDefault(key);
            buckets[key] = (current.Sales, current.Commission, current.Subscriptions + payment.Amount);
        }
        return buckets.OrderBy(x => x.Key).Select(x => new MonthlyRevenuePoint(x.Key.ToString("MMM yyyy", CultureInfo.InvariantCulture),
            x.Value.Sales, x.Value.Commission, x.Value.Subscriptions)).ToList();
    }

    private StoreReportFilters Resolve(DateTime? from, DateTime? to, string? status)
    {
        var localToday = calendar.ToLocal(DateTime.UtcNow).Date;
        var start = (from?.Date ?? new DateTime(localToday.Year, localToday.Month, 1));
        var end = to?.Date ?? localToday;
        if (start > end) (start, end) = (end, start);
        if (end > localToday.AddDays(1)) end = localToday;
        var allowed = new[] { "processing", "shipped", "delivered", "cancelled" };
        return new StoreReportFilters(start, end, allowed.Contains(status, StringComparer.OrdinalIgnoreCase) ? status : null);
    }

    private (DateTime From, DateTime Until) UtcBounds(StoreReportFilters filters)
        => (calendar.ToUtc(filters.From), calendar.ToUtc(filters.To.AddDays(1)));

    private static string Csv(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
}
