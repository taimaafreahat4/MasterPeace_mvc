using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StockMind.Data;
using StockMind.Models.Database;

namespace StockMind.Controllers;

[Authorize(Roles = "buyer,seller,admin")]
public sealed class OrdersController(StockMindDb db, BusinessCalendar calendar) : StockController
{
    private IQueryable<Models.Database.Order> Orders => db.Orders.Where(o => User.IsInRole("admin") || o.BuyerId == UserId);

    public async Task<IActionResult> Index() => View(await Orders.OrderByDescending(o => o.CreatedAt).Take(100).ToListAsync());

    [Authorize(Roles = "admin"), HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> AdminList(bool rowsOnly = false, CancellationToken cancellationToken = default,
        bool pdf = false, string? status = null, string? q = null)
    {
        var orders = await Orders.AsNoTracking()
            .Include(order => order.OrderItems).ThenInclude(item => item.Seller)
            .Include(order => order.Shipments).ThenInclude(shipment => shipment.ShipmentEvents).AsSplitQuery()
            .OrderByDescending(order => order.CreatedAt).ThenByDescending(order => order.OrderId)
            .Take(100).ToListAsync(cancellationToken);
        if (pdf) return File(StockMind.Services.AdminReportPdf.Orders(orders, status, q), "application/pdf", $"stockmind-orders-{DateTime.UtcNow:yyyy-MM-dd}.pdf");
        return rowsOnly
            ? PartialView("_AdminOrderRows", orders)
            : View(orders);
    }

    [Authorize(Roles = "admin"), HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> PendingDeliveryCount(CancellationToken cancellationToken)
        => Json(await Orders.CountAsync(order => order.OrderStatus == "processing"
            && order.EstimatedDeliveryAt == null
            && order.Shipments.Any(shipment => shipment.ShipmentStatus == "processing"), cancellationToken));

    public async Task<IActionResult> Details(long id)
    {
        var order = await Orders.Include(o => o.OrderItems).ThenInclude(i => i.Review)
            .Include(o => o.Payments).Include(o => o.Shipments).ThenInclude(s => s.ShipmentEvents)
            .AsSplitQuery().SingleOrDefaultAsync(o => o.OrderId == id);
        return order is null ? NotFound() : View(order);
    }

    [Authorize(Roles = "buyer,seller")]
    public async Task<IActionResult> Confirmation(long id)
    {
        var order = await Orders.AsNoTracking()
            .Include(o => o.OrderItems).ThenInclude(item => item.Listing).ThenInclude(listing => listing.Product)
            .ThenInclude(product => product.ProductImages.Where(image => image.IsPrimary))
            .Include(o => o.Payments)
            .SingleOrDefaultAsync(o => o.OrderId == id);
        return order is null ? NotFound() : View("~/Views/Preview/checkout/confirmation/confirmation.cshtml", order);
    }

    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Track(long id, string? orderNumber, bool shipmentOnly = false, CancellationToken cancellationToken = default)
    {
        var order = await Orders.AsNoTracking().Include(o => o.Shipments).ThenInclude(s => s.ShipmentEvents)
            .SingleOrDefaultAsync(o => id > 0 ? o.OrderId == id : o.OrderNumber == orderNumber, cancellationToken);
        if (order is null) return NotFound();
        ViewData["EstimatedDeliveryLocal"] = order.EstimatedDeliveryAt is DateTime eta ? calendar.ToLocal(eta) : null;
        if (!shipmentOnly && (User.IsInRole("buyer") || User.IsInRole("seller")))
            ViewData["PaidOrderInvoiceId"] = await PaymentInvoices.ForAccount(db, UserId).Where(p => p.OrderId == order.OrderId)
                .OrderByDescending(p => p.PaidAt).ThenByDescending(p => p.PaymentId)
                .Select(p => (long?)p.PaymentId).FirstOrDefaultAsync(cancellationToken);
        if (order.OrderStatus == "delivered" && order.BuyerId == UserId && !User.IsInRole("admin"))
        {
            ViewData["CanLeaveOrderFeedback"] = true;
            ViewData["OrderFeedback"] = await FindOrderFeedback(order.OrderId, cancellationToken);
        }
        return shipmentOnly
            ? PartialView("~/Views/Preview/checkout/tracking/_ShipmentTracking.cshtml", order)
            : View("~/Views/Preview/checkout/tracking/tracking.cshtml", order);
    }

    [Authorize(Roles = "buyer,seller")]
    public async Task<IActionResult> Feedback(long id, int? rating, CancellationToken cancellationToken)
    {
        var order = await Orders.AsNoTracking().Include(o => o.OrderItems).ThenInclude(i => i.Review)
            .SingleOrDefaultAsync(o => o.OrderId == id && o.BuyerId == UserId, cancellationToken);
        if (order is null) return NotFound();
        if (order.OrderStatus != "delivered") return RedirectToAction(nameof(Track), new { id });
        ViewData["OrderFeedback"] = await FindOrderFeedback(id, cancellationToken);
        ViewData["InitialOrderRating"] = rating is >= 1 and <= 5 ? rating : null;
        return View("~/Views/Preview/checkout/feedback/feedback.cshtml", order);
    }

    [Authorize(Roles = "buyer,seller"), HttpPost]
    public async Task<IActionResult> SubmitOrderFeedback(long id, byte rating, string? comment, CancellationToken cancellationToken)
    {
        var message = comment?.Trim();
        if (!ModelState.IsValid || rating is < 1 or > 5 || message?.Length > 500)
        {
            TempData["OrderFeedbackError"] = "Choose a rating from 1 to 5 and keep your comment within 500 characters.";
            return RedirectToAction(nameof(Feedback), new { id });
        }

        await using var transaction = await Commerce.Lock(db);
        var order = await db.Orders.AsNoTracking()
            .Where(o => o.OrderId == id && o.BuyerId == UserId)
            .Select(o => new { o.OrderStatus, Name = o.Buyer!.FullName }).SingleOrDefaultAsync(cancellationToken);
        if (order is null) return NotFound();
        if (order.OrderStatus != "delivered") return RedirectToAction(nameof(Track), new { id });

        if (await FindOrderFeedback(id, cancellationToken) is null)
        {
            var firstName = order.Name?.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            db.SiteFeedbacks.Add(new SiteFeedback
            {
                OrderId = id, UserId = UserId, SourceType = "order", Category = SiteFeedback.OrderFeedbackCategory,
                DisplayName = string.IsNullOrWhiteSpace(firstName) ? "Stock Mind customer" : firstName,
                Rating = rating, Message = string.IsNullOrWhiteSpace(message) ? $"Rated this order {rating} out of 5 stars." : message,
                ApprovalStatus = "pending"
            });
            await db.SaveChangesAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
        TempData["OrderFeedbackSubmitted"] = true;
        return RedirectToAction(nameof(Feedback), new { id });
    }

    private Task<SiteFeedback?> FindOrderFeedback(long id, CancellationToken cancellationToken) =>
        db.SiteFeedbacks.AsNoTracking().Where(f => f.OrderId == id && f.UserId == UserId)
            .OrderByDescending(f => f.FeedbackId).FirstOrDefaultAsync(cancellationToken);

    [HttpGet("/checkout/tracking/tracking.html")]
    [HttpGet("/checkout/confirmation/confirmation.html")]
    [HttpGet("/checkout/feedback/feedback.html")]
    public async Task<IActionResult> LegacyOrder(string? order)
    {
        if (string.IsNullOrWhiteSpace(order)) return RedirectToAction(nameof(Index));
        var numeric = long.TryParse(order, out var id);
        var match = await Orders.AsNoTracking()
            .Where(o => o.OrderNumber == order || (numeric && o.OrderId == id))
            .Select(o => (long?)o.OrderId).FirstOrDefaultAsync();
        if (match is null) return NotFound();

        var path = Request.Path.Value ?? "";
        var action = path.Contains("/tracking/", StringComparison.OrdinalIgnoreCase) ? nameof(Track)
            : path.Contains("/confirmation/", StringComparison.OrdinalIgnoreCase) && (User.IsInRole("buyer") || User.IsInRole("seller")) ? nameof(Confirmation)
            : path.Contains("/feedback/", StringComparison.OrdinalIgnoreCase) && (User.IsInRole("buyer") || User.IsInRole("seller")) ? nameof(Feedback)
            : nameof(Details);
        return RedirectToAction(action, new { id = match.Value });
    }

    [Authorize(Roles = "buyer,seller"), HttpPost]
    public async Task<IActionResult> Review(long id, byte rating, string? comment, bool fromFeedback = false)
    {
        if (rating is < 1 or > 5 || comment?.Length > 2000) return BadRequest();
        await using var transaction = await Commerce.Lock(db);
        var item = await db.OrderItems.SingleOrDefaultAsync(i => i.OrderItemId == id
            && i.Order.BuyerId == UserId && i.Order.OrderStatus == "delivered");
        if (item is null) return NotFound();
        if (!await db.Reviews.AnyAsync(r => r.OrderItemId == id && r.ReviewerId == UserId))
        {
            db.Reviews.Add(new() { OrderItemId = id, ReviewerId = UserId, Rating = rating,
                Comment = comment, ApprovalStatus = "pending" });
            await db.SaveChangesAsync();
        }
        await transaction.CommitAsync();
        return RedirectToAction(fromFeedback ? nameof(Feedback) : nameof(Details), new { id = item.OrderId });
    }
}



