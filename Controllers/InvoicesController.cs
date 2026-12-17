using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StockMind.Data;
using StockMind.Models;

namespace StockMind.Controllers;

[Authorize(Roles = "buyer,seller")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class InvoicesController(StockMindDb db) : StockController
{
    [HttpGet]
    public async Task<IActionResult> Index(string? q, int page = 1, CancellationToken cancellationToken = default)
    {
        const int pageSize = 15;
        var search = (q ?? "").Trim();
        if (search.Length > 100) search = search[..100];
        var payments = PaymentInvoices.ForAccount(db, UserId);
        if (search.Length > 0)
        {
            var exactInvoice = InvoiceNumber.TryParse(search, out var paymentId);
            payments = payments.Where(payment => (exactInvoice && payment.PaymentId == paymentId)
                || (payment.OrderId != null && payment.Order!.OrderNumber.Contains(search))
                || (payment.SubscriptionId != null && payment.Subscription!.Plan.PlanName.Contains(search)));
        }

        var total = await payments.CountAsync(cancellationToken);
        var pageCount = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize));
        page = Math.Clamp(page, 1, pageCount);
        var rows = await payments.OrderByDescending(p => p.PaidAt).ThenByDescending(p => p.PaymentId)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(p => new InvoiceSummary(p.PaymentId, p.PaidAt!.Value, p.Amount, p.Currency, p.PaymentMethod,
                p.OrderId == null ? null : p.Order!.OrderNumber,
                p.SubscriptionId == null ? null : p.Subscription!.Plan.PlanName))
            .ToListAsync(cancellationToken);
        return View(new InvoiceList(rows, search, page, pageCount, total));
    }

    [HttpGet]
    public async Task<IActionResult> Details(long id, CancellationToken cancellationToken)
    {
        var payment = await PaymentInvoices.ForAccount(db, UserId)
            .Include(p => p.Order).ThenInclude(o => o!.OrderItems).ThenInclude(item => item.Seller)
            .Include(p => p.Subscription).ThenInclude(s => s!.Plan)
            .Include(p => p.User).AsSplitQuery()
            .SingleOrDefaultAsync(p => p.PaymentId == id, cancellationToken);
        if (payment is null) return NotFound();

        var summary = new InvoiceSummary(payment.PaymentId, payment.PaidAt!.Value, payment.Amount, payment.Currency,
            payment.PaymentMethod, payment.Order?.OrderNumber, payment.Subscription?.Plan.PlanName);
        if (payment.Order is { } order)
        {
            var lines = order.OrderItems.OrderBy(item => item.OrderItemId).Select(item =>
                new InvoiceLine(item.ProductNameSnapshot, item.Seller.StoreName, item.Quantity, item.UnitsPerLot,
                    item.UnitPrice, item.LineTotal)).ToArray();
            var address = string.Join(", ", new[] { order.ShippingAddress, order.ShippingCity, order.ShippingCountry }
                .Where(value => !string.IsNullOrWhiteSpace(value)));
            return View(new InvoiceDetail(summary, order.ShippingName, address, order.OrderId, order.Subtotal,
                order.ShippingFee, order.ServiceFee, order.GrandTotal, lines));
        }

        var checkout = await db.Set<SubscriptionCheckout>().AsNoTracking()
            .Where(item => item.SubscriptionId == payment.SubscriptionId)
            .Select(item => new { item.FullName, item.StoreName, item.Country }).SingleOrDefaultAsync(cancellationToken);
        var billTo = checkout?.FullName ?? payment.User?.FullName ?? User.Identity?.Name ?? "StockMind";
        var billingAddress = string.Join(", ", new[] { checkout?.StoreName, checkout?.Country }
            .Where(value => !string.IsNullOrWhiteSpace(value)));
        var planLine = new InvoiceLine(summary.PlanName ?? "StockMind subscription", null, 1, null, payment.Amount, payment.Amount);
        return View(new InvoiceDetail(summary, billTo, billingAddress, null, payment.Amount, 0, 0, payment.Amount, [planLine]));
    }
}
