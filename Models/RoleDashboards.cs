using StockMind.Models.Database;

namespace StockMind.Models;

public sealed record BuyerDashboard(string Name, IReadOnlyList<Order> Orders)
{
    public int Completed => Orders.Count(o => o.OrderStatus is "delivered" or "completed");
    public int Pending => Orders.Count(o => o.OrderStatus == "pending");
    public int Processing => Orders.Count(o => o.OrderStatus is "processing" or "shipped");
    public int Cancelled => Orders.Count(o => o.OrderStatus == "cancelled");
    public decimal TotalSpent => Orders.Where(o => o.OrderStatus != "cancelled").Sum(o => o.GrandTotal);
}

public sealed record AdminDashboard(
    int PendingProducts, int ApprovedProducts, int PendingFeedback, int OrderCount,
    IReadOnlyList<Product> ProductQueue, IReadOnlyList<SiteFeedback> FeedbackQueue, IReadOnlyList<Order> RecentOrders,
    AdminFinancialSnapshot Financial);

public sealed record AdminFinancialSnapshot(int Users, int Sellers, int Buyers, int Stores, int ActiveStores,
    int PendingStores, int Products, int ActiveProducts, int AvailableInventory, int SoldUnits,
    int PaidOrders, int PendingOrders, int CompletedOrders, int CancelledOrders,
    decimal GrossMarketplaceSales, decimal NetMarketplaceSales, decimal TotalCommission,
    decimal CurrentMonthCommission, decimal OutstandingCommission, decimal CollectedCommission,
    decimal SellerEarnings, decimal AiSubscriptionRevenue, int ActiveSubscriptions,
    int FreeSubscriptions, int PaidSubscriptions, int ExpiredSubscriptions,
    decimal TotalPlatformEarned, decimal TotalPlatformCollected, int UnreadSellerMessages);

public sealed record SellerFinancialDashboard(int SoldUnits, int PaidOrderCount, decimal GrossSales,
    decimal NetSales, decimal Commission, decimal SellerEarnings, decimal CurrentMonthSales,
    decimal CurrentMonthCommission, decimal CurrentMonthEarnings, decimal CommissionDue,
    IReadOnlyList<MonthlyFinancialStatement> Statements);

public sealed record SellerDashboard(IReadOnlyList<Listing> Active, IReadOnlyList<Listing> Listings,
    SellerFinancialDashboard Finance)
{
    public int Units => Active.Sum(l => l.ListingQuantity);
    public decimal Value => Active.Sum(l => l.SellingMethod == "whole_lot"
        ? (l.LotPrice ?? 0) * (l.ListingQuantity / (l.LotUnits ?? 1))
        : (l.UnitPrice ?? 0) * l.ListingQuantity);
}
