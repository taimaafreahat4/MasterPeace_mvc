using StockMind.Models.Database;

namespace StockMind.Models;

public sealed record StoreReportFilters(DateTime From, DateTime To, string? OrderStatus);

public sealed record StoreReportRow(
    long SellerId, string StoreName, string SellerName, string Email, string VerificationStatus,
    DateTime RegisteredAt, int ProductCount, int AvailableUnits, int SoldUnits, int PaidOrders,
    decimal GrossProductSales, decimal NetProductSales, decimal Commission, decimal SellerEarnings,
    decimal OutstandingCommission, decimal AiSubscriptionRevenue, DateTime? LastActivity);

public sealed record StoreReportsPage(StoreReportFilters Filters, IReadOnlyList<StoreReportRow> Stores,
    int StoreCount, int ActiveStores, int PendingStores, int ProductCount, int AvailableUnits,
    int SoldUnits, int PaidOrders, decimal NetProductSales, decimal Commission,
    decimal AiSubscriptionRevenue, IReadOnlyList<MonthlyRevenuePoint> MonthlyRevenue);

public sealed record MonthlyRevenuePoint(string Label, decimal Sales, decimal Commission, decimal SubscriptionRevenue);

public sealed record StoreProductPerformance(long? ProductId, string Name, string Category, string? ImageUrl,
    int Available, int Sold, decimal GrossSales, decimal Commission, decimal SellerEarnings);

public sealed record StoreOrderPerformance(long OrderId, string OrderNumber, DateTime PaidAt, string Buyer,
    string OrderStatus, string PaymentStatus, string Products, int Quantity, decimal GrossSales,
    decimal Commission, decimal SellerEarnings);

public sealed record StoreReportsDetail(SellerProfile Store, StoreReportFilters Filters,
    int AvailableUnits, int ProductCount, int SoldUnits, int PaidOrderCount,
    decimal GrossSales, decimal NetSales, decimal Commission, decimal SellerEarnings,
    decimal OutstandingCommission, decimal AiSubscriptionRevenue,
    IReadOnlyList<StoreProductPerformance> Products, IReadOnlyList<StoreOrderPerformance> Orders,
    IReadOnlyList<MarketplaceCommissionEntry> Entries, IReadOnlyList<MonthlyFinancialStatement> Statements,
    IReadOnlyList<SettlementReceipt> Settlements, IReadOnlyList<CommissionPaymentBatch> CommissionPayments,
    IReadOnlyList<MonthlyRevenuePoint> MonthlyRevenue);

public sealed record StatementDetail(MonthlyFinancialStatement Statement,
    IReadOnlyList<MarketplaceCommissionEntry> Entries, IReadOnlyList<SettlementReceipt> Settlements);

public sealed record SellerStatementsPage(SellerProfile Seller, IReadOnlyList<MonthlyFinancialStatement> Statements,
    DateTime CurrentMonth, decimal CurrentMonthSales, decimal CurrentMonthCommission, decimal CurrentMonthEarnings,
    decimal CurrentMonthCommissionDue, IReadOnlyList<CommissionPaymentBatch> CommissionPayments);
