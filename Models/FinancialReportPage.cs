namespace StockMind.Models;

public sealed record PlatformPaymentRow(DateTime PaidAt, string Type, long SellerId, string Store,
    string Description, string Reference, decimal Amount, string Currency, string DetailsUrl);

public sealed record MonthlyCommissionRow(long Id, long SellerId, string Store, DateTime Month, int Units,
    decimal Sales, decimal Commission, decimal Collected, decimal Outstanding, bool Finalized);

public sealed record FinancialReportPage(string Month, string Period, string Type,
    IReadOnlyList<PlatformPaymentRow> Payments, IReadOnlyList<MonthlyCommissionRow> Statements,
    decimal TotalOutstanding)
{
    public decimal SubscriptionIncome => Payments.Where(p => p.Type == "subscription" && p.Currency == "JOD").Sum(p => p.Amount);
    public decimal CommissionIncome => Payments.Where(p => p.Type == "commission" && p.Currency == "JOD").Sum(p => p.Amount);
    public decimal TotalReceived => SubscriptionIncome + CommissionIncome;
    public IEnumerable<PlatformPaymentRow> VisiblePayments => Type == "all" ? Payments : Payments.Where(p => p.Type == Type);
}
