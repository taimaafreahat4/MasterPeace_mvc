using Microsoft.EntityFrameworkCore;
using StockMind.Models.Database;

namespace StockMind.Data;

public sealed class CommissionAccountingService(StockMindDb db, BusinessCalendar calendar)
{
    public const decimal MarketplaceRate = 0.30m;
    public async Task RecordPaidOrderInCurrentTransactionAsync(long orderId, CancellationToken cancellationToken = default)
    {
        var order = await db.Orders.Include(x => x.Payments).Include(x => x.OrderItems).ThenInclude(x => x.Listing)
            .ThenInclude(x => x.Product).ThenInclude(x => x.Seller)
            .SingleOrDefaultAsync(x => x.OrderId == orderId, cancellationToken);
        if (order is null || order.OrderStatus == "cancelled") return;

        var payment = order.Payments.Where(x => x.OrderId == orderId && x.SubscriptionId == null
                && x.PaymentStatus == "paid" && x.PaidAt != null && x.Amount > 0)
            .OrderBy(x => x.PaidAt).ThenBy(x => x.PaymentId).FirstOrDefault();
        if (payment is null) return;

        var paidAt = DateTime.SpecifyKind(payment.PaidAt!.Value, DateTimeKind.Utc);
        var paidMonth = calendar.MonthStart(paidAt);
        var currentMonth = calendar.MonthStart(DateTime.UtcNow);

        var affectedMonths = new HashSet<(long SellerId, DateTime Month)>();
        foreach (var item in order.OrderItems)
        {
            var idempotencyKey = $"sale:{order.OrderId}:{item.OrderItemId}";
            if (await db.MarketplaceCommissionEntries.AnyAsync(x => x.IdempotencyKey == idempotencyKey, cancellationToken)) continue;

            var wasFinalized = await db.MonthlyFinancialStatements.AnyAsync(x => x.SellerId == item.SellerId
                && x.StatementMonth == paidMonth && x.FinalizedAt != null, cancellationToken);
            var settlementMonth = paidMonth;
            if (wasFinalized)
            {
                settlementMonth = currentMonth;
                while (await db.MonthlyFinancialStatements.AnyAsync(x => x.SellerId == item.SellerId
                    && x.StatementMonth == settlementMonth && x.FinalizedAt != null, cancellationToken))
                    settlementMonth = settlementMonth.AddMonths(1);
            }
            affectedMonths.Add((item.SellerId, settlementMonth));
            var netSales = item.LineTotal;
            var commission = Math.Round(netSales * MarketplaceRate, 2, MidpointRounding.AwayFromZero);
            var physicalQuantity = checked(item.Quantity * (item.UnitsPerLot ?? 1));
            var product = item.Listing.Product;
            db.MarketplaceCommissionEntries.Add(new MarketplaceCommissionEntry
            {
                SellerId = item.SellerId,
                OrderId = order.OrderId,
                OrderItemId = item.OrderItemId,
                ProductId = product.ProductId,
                SourcePaymentId = payment.PaymentId,
                EntryType = wasFinalized ? "Adjustment" : "Sale",
                IdempotencyKey = idempotencyKey,
                StoreNameSnapshot = product.Seller.StoreName,
                ProductNameSnapshot = item.ProductNameSnapshot,
                Currency = payment.Currency.Trim(),
                Quantity = physicalQuantity,
                UnitPrice = item.UnitPrice,
                GrossProductSales = netSales,
                DiscountAmount = 0,
                RefundAmount = 0,
                NetProductSales = netSales,
                CommissionRate = MarketplaceRate,
                CommissionAmount = commission,
                SellerEarnings = netSales - commission,
                PaymentStatusSnapshot = payment.PaymentStatus,
                TransactionAt = paidAt,
                EligibilityAt = wasFinalized ? DateTime.UtcNow : paidAt,
                SettlementMonth = settlementMonth,
                CreatedAt = DateTime.UtcNow
            });
        }

        await db.SaveChangesAsync(cancellationToken);
        foreach (var (sellerId, month) in affectedMonths)
            await RefreshStatementAsync(sellerId, month, cancellationToken);
    }

    public async Task ReconcileAsync(CancellationToken cancellationToken = default)
    {
        await using var transaction = await Commerce.Lock(db);
        var eligibleOrders = await db.Orders.AsNoTracking()
            .Where(x => x.OrderStatus != "cancelled" && x.Payments.Any(p => p.SubscriptionId == null
                && p.PaymentStatus == "paid" && p.PaidAt != null && p.Amount > 0))
            .OrderBy(x => x.OrderId).Select(x => x.OrderId).ToListAsync(cancellationToken);
        foreach (var orderId in eligibleOrders)
            await RecordPaidOrderInCurrentTransactionAsync(orderId, cancellationToken);

        var nowLocal = calendar.ToLocal(DateTime.UtcNow);
        var currentMonth = new DateTime(nowLocal.Year, nowLocal.Month, 1);
        var sellers = await db.SellerProfiles.AsNoTracking().Select(x => new { x.SellerId, x.StoreName, x.CreatedAt })
            .ToListAsync(cancellationToken);
        foreach (var seller in sellers)
        {
            var firstLocal = calendar.ToLocal(DateTime.SpecifyKind(seller.CreatedAt, DateTimeKind.Utc));
            var month = new DateTime(firstLocal.Year, firstLocal.Month, 1);
            while (month <= currentMonth)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var statement = await db.MonthlyFinancialStatements.SingleOrDefaultAsync(x => x.SellerId == seller.SellerId
                    && x.StatementMonth == month, cancellationToken);
                if (statement is null)
                {
                    statement = new MonthlyFinancialStatement
                    {
                        SellerId = seller.SellerId, StatementMonth = month, StoreNameSnapshot = seller.StoreName,
                        Currency = "JOD", CommissionRate = MarketplaceRate, StatementStatus = "Pending", GeneratedAt = DateTime.UtcNow
                    };
                    db.MonthlyFinancialStatements.Add(statement);
                }
                if (statement.FinalizedAt is not null)
                {
                    await db.MarketplaceCommissionEntries.Where(x => x.SellerId == statement.SellerId
                        && x.SettlementMonth == statement.StatementMonth && x.StatementId == null)
                        .ExecuteUpdateAsync(update => update.SetProperty(x => x.StatementId, statement.StatementId), cancellationToken);
                }
                if (statement.FinalizedAt is null)
                {
                    await EnsureMonthlyCommissionRoundingAsync(seller.SellerId, month, cancellationToken);
                    await db.SaveChangesAsync(cancellationToken);
                    await PopulateStatementAsync(statement, cancellationToken);
                    if (month < currentMonth)
                    {
                        statement.FinalizedAt = DateTime.UtcNow;
                        statement.StatementStatus = statement.OutstandingAmount > 0 ? "Awaiting Settlement"
                            : statement.OutstandingAmount < 0 ? "Adjusted" : "Finalized";
                    }
                }
                month = month.AddMonths(1);
            }
        }
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task RefreshStatementAsync(long sellerId, DateTime month, CancellationToken cancellationToken = default)
    {
        var statement = await db.MonthlyFinancialStatements.SingleOrDefaultAsync(x => x.SellerId == sellerId
            && x.StatementMonth == month, cancellationToken);
        if (statement is null)
        {
            var storeName = await db.SellerProfiles.Where(x => x.SellerId == sellerId).Select(x => x.StoreName).SingleAsync(cancellationToken);
            statement = new MonthlyFinancialStatement { SellerId = sellerId, StatementMonth = month,
                StoreNameSnapshot = storeName, Currency = "JOD", CommissionRate = MarketplaceRate,
                StatementStatus = "Pending", GeneratedAt = DateTime.UtcNow };
            db.MonthlyFinancialStatements.Add(statement);
        }
        if (statement.FinalizedAt is null)
        {
            await EnsureMonthlyCommissionRoundingAsync(sellerId, month, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            await PopulateStatementAsync(statement, cancellationToken);
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task EnsureMonthlyCommissionRoundingAsync(long sellerId, DateTime month, CancellationToken cancellationToken)
    {
        var period = month.ToString("yyyyMM", System.Globalization.CultureInfo.InvariantCulture);
        var entries = db.MarketplaceCommissionEntries.AsNoTracking().Where(x => x.SellerId == sellerId && x.SettlementMonth == month);
        var netSales = await entries.SumAsync(x => (decimal?)x.NetProductSales, cancellationToken) ?? 0;
        var recordedCommission = await entries.SumAsync(x => (decimal?)x.CommissionAmount, cancellationToken) ?? 0;
        var expectedCommission = Math.Round(netSales * 0.30m, 2, MidpointRounding.AwayFromZero);
        var difference = expectedCommission - recordedCommission;
        if (difference == 0) return;
        var prefix = $"rounding:{sellerId}:{period}:";
        var version = await db.MarketplaceCommissionEntries.AsNoTracking().CountAsync(x => x.SellerId == sellerId
            && x.IdempotencyKey.StartsWith(prefix), cancellationToken) + 1;
        var storeName = await db.SellerProfiles.AsNoTracking().Where(x => x.SellerId == sellerId)
            .Select(x => x.StoreName).SingleAsync(cancellationToken);
        var now = DateTime.UtcNow;
        db.MarketplaceCommissionEntries.Add(new MarketplaceCommissionEntry
        {
            SellerId = sellerId, EntryType = "Adjustment", IdempotencyKey = prefix + version,
            StoreNameSnapshot = storeName, ProductNameSnapshot = "Monthly commission rounding reconciliation",
            Currency = "JOD", Quantity = 0, UnitPrice = 0, GrossProductSales = 0, DiscountAmount = 0,
            RefundAmount = 0, NetProductSales = 0, CommissionRate = MarketplaceRate,
            CommissionAmount = difference, SellerEarnings = -difference, PaymentStatusSnapshot = "paid",
            TransactionAt = now, EligibilityAt = now, SettlementMonth = month, CreatedAt = now
        });
    }

    private async Task PopulateStatementAsync(MonthlyFinancialStatement statement, CancellationToken cancellationToken)
    {
        await db.MarketplaceCommissionEntries.Where(x => x.SellerId == statement.SellerId
            && x.SettlementMonth == statement.StatementMonth && x.StatementId == null)
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.StatementId, statement.StatementId), cancellationToken);
        var entries = db.MarketplaceCommissionEntries.AsNoTracking().Where(x => x.SellerId == statement.SellerId
            && x.SettlementMonth == statement.StatementMonth);
        statement.EligibleOrderCount = await entries.Where(x => x.OrderId != null).Select(x => x.OrderId).Distinct().CountAsync(cancellationToken);
        statement.QuantitySold = await entries.SumAsync(x => (int?)x.Quantity, cancellationToken) ?? 0;
        statement.GrossProductSales = await entries.SumAsync(x => (decimal?)x.GrossProductSales, cancellationToken) ?? 0;
        statement.DiscountAmount = await entries.SumAsync(x => (decimal?)x.DiscountAmount, cancellationToken) ?? 0;
        statement.RefundAmount = await entries.SumAsync(x => (decimal?)x.RefundAmount, cancellationToken) ?? 0;
        statement.NetProductSales = await entries.SumAsync(x => (decimal?)x.NetProductSales, cancellationToken) ?? 0;
        statement.CommissionAmount = await entries.SumAsync(x => (decimal?)x.CommissionAmount, cancellationToken) ?? 0;
        statement.SellerEarnings = await entries.SumAsync(x => (decimal?)x.SellerEarnings, cancellationToken) ?? 0;
        statement.SettledAmount = await db.SettlementReceipts.AsNoTracking().Where(x => x.StatementId == statement.StatementId
            && x.ReceiptStatus == "Confirmed").SumAsync(x => (decimal?)x.Amount, cancellationToken) ?? 0;
        statement.OutstandingAmount = statement.CommissionAmount - statement.SettledAmount;
        statement.LastSettlementAt = await db.SettlementReceipts.AsNoTracking().Where(x => x.StatementId == statement.StatementId
            && x.ReceiptStatus == "Confirmed").MaxAsync(x => (DateTime?)x.ConfirmedAt, cancellationToken);
    }
}
