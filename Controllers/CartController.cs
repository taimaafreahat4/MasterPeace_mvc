using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using StockMind.Data;
using StockMind.Models;
using StockMind.Models.Database;
using StockMind.Services;

namespace StockMind.Controllers;

public sealed class CartController(StockMindDb db, PayPalPaymentService payPal) : StockController
{
    internal const int MaximumQuantity = 100000;
    private const string GuestCartSessionKey = "StockMind.GuestCart.Items";
    private const string PendingPayPalCartSessionKey = "StockMind.PayPal.Cart";
    private IQueryable<CartItem> Items => db.CartItems.Where(i => i.Cart.UserId == UserId)
        .Include(i => i.Listing.Product.Inventory)
        .Include(i => i.Listing.Product.Category).Include(i => i.Listing.Product.Seller)
        .Include(i => i.Listing.Product.ProductImages.Where(image => image.IsPrimary));

    public async Task<IActionResult> Index()
    {
        if (User.IsInRole("buyer") || User.IsInRole("seller"))
        {
            await ImportGuestCartAsync(db, HttpContext.Session, UserId, User.IsInRole("seller"));
            ViewBag.IsGuest = false;
            var buyerItems = await Items.ToListAsync();
            ViewBag.CartCount = buyerItems.Count;
            return await CartViewAsync(buyerItems);
        }

        ViewBag.IsGuest = true;
        var lines = ReadGuestCart(HttpContext.Session);
        ViewBag.CartCount = lines.Count;
        if (lines.Count == 0) return await CartViewAsync(Array.Empty<CartItem>());

        var ids = lines.Select(line => line.ListingId).Distinct().ToArray();
        var listings = await Commerce.Available(db).Where(listing => ids.Contains(listing.ListingId))
            .Include(listing => listing.Product.Inventory)
            .Include(listing => listing.Product.Category).Include(listing => listing.Product.Seller)
            .Include(listing => listing.Product.ProductImages.Where(image => image.IsPrimary))
            .ToDictionaryAsync(listing => listing.ListingId);
        var guestItems = lines.Where(line => listings.ContainsKey(line.ListingId))
            .Select(line => new CartItem { ListingId = line.ListingId, Quantity = line.Quantity, Listing = listings[line.ListingId] })
            .ToList();
        return await CartViewAsync(guestItems);
    }

    private async Task<ViewResult> CartViewAsync(IReadOnlyList<CartItem> items)
    {
        ViewBag.AvailableUnits = await Commerce.AvailableUnitsAsync(db, items.Select(i => i.Listing));
        return View("Index", items);
    }

    [HttpPost]
    public async Task<IActionResult> Set(long id, int quantity, bool add = false, bool checkout = false,
        string? returnUrl = null, string? operation = null, bool requireExisting = false)
    {
        var ajax = string.Equals(Request.Headers["X-Requested-With"], "XMLHttpRequest", StringComparison.OrdinalIgnoreCase);
        if (!ModelState.IsValid || id <= 0 || quantity is < 0 or > MaximumQuantity
            || operation is not (null or "set" or "increase" or "decrease")
            || (operation is "increase" or "decrease") && quantity == 0)
            return ajax ? BadRequest(new { success = false, error = "cartQuantityInvalid" }) : BadRequest();
        var mode = operation ?? (quantity > 0 && (add || checkout && CanPlaceMarketplaceOrders()) ? "increase" : "set");
        var listingQuery = Commerce.Available(db).Where(candidate => candidate.ListingId == id);
        if (User.IsInRole("seller")) listingQuery = listingQuery.Where(candidate => candidate.Product.Seller.UserId != UserId);

        IActionResult Failure(string error) => ajax
            ? Conflict(new { success = false, error })
            : Notice("quantity-unavailable", "Cart");

        int DesiredQuantity(int? current) => mode switch
        {
            "increase" => (current ?? 0) + quantity,
            "decrease" => (current ?? 0) - quantity,
            _ => quantity
        };

        async Task<string?> CheckQuantityAsync(int? current, int desired)
        {
            if ((requireExisting || mode == "decrease") && current is null) return "cartItemMissing";
            if (desired is < 0 or > MaximumQuantity) return "cartQuantityInvalid";
            if (desired == 0) return null;
            var listing = await listingQuery.SingleOrDefaultAsync(HttpContext.RequestAborted);
            if (listing is null) return "cartUnavailable";
            return await Commerce.CanFulfillAsync(db, listing, desired, HttpContext.RequestAborted) ? null : "cartQuantityUnavailable";
        }

        if (!CanPlaceMarketplaceOrders())
        {
            var guestLines = ReadGuestCart(HttpContext.Session);
            var existingGuestLine = guestLines.SingleOrDefault(line => line.ListingId == id);
            var desired = DesiredQuantity(existingGuestLine?.Quantity);
            if (await CheckQuantityAsync(existingGuestLine?.Quantity, desired) is { } error) return Failure(error);
            if (desired == 0)
            {
                guestLines.RemoveAll(line => line.ListingId == id);
            }
            else
            {
                if (existingGuestLine is null) guestLines.Add(new GuestCartLine { ListingId = id, Quantity = desired });
                else existingGuestLine.Quantity = desired;
            }
            WriteGuestCart(HttpContext.Session, guestLines);
            if (ajax) return Json(new { success = true, cartCount = guestLines.Count, quantity = desired });
            if (add && Url.IsLocalUrl(returnUrl)) return LocalRedirect(returnUrl!);
            return RedirectToAction(nameof(Index));
        }

        await using var transaction = await Commerce.Lock(db);
        var item = await db.CartItems.SingleOrDefaultAsync(i => i.Cart.UserId == UserId && i.ListingId == id, HttpContext.RequestAborted);
        var desiredQuantity = DesiredQuantity(item?.Quantity);
        if (await CheckQuantityAsync(item?.Quantity, desiredQuantity) is { } updateError) return Failure(updateError);
        if (desiredQuantity == 0)
        {
            if (item is not null) db.CartItems.Remove(item);
        }
        else
        {
            if (item is null)
            {
                var cart = await db.Carts.SingleOrDefaultAsync(c => c.UserId == UserId);
                if (cart is null)
                {
                    cart = new Cart { UserId = UserId };
                    db.Carts.Add(cart);
                }
                db.CartItems.Add(new CartItem { Cart = cart, ListingId = id, Quantity = desiredQuantity });
                cart.UpdatedAt = DateTime.UtcNow;
            }
            else item.Quantity = desiredQuantity;
        }
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        if (ajax)
        {
            var cartCount = await db.CartItems.CountAsync(cartItem => cartItem.Cart.UserId == UserId);
            return Json(new { success = true, cartCount, quantity = desiredQuantity });
        }
        if (add && Url.IsLocalUrl(returnUrl)) return LocalRedirect(returnUrl!);
        return RedirectToAction(checkout && quantity > 0 ? nameof(Checkout) : nameof(Index));
    }

    public async Task<IActionResult> Checkout()
    {
        if (!CanPlaceMarketplaceOrders())
            return RedirectToAction("Login", "Account", new { returnUrl = Url.Action(nameof(Checkout), "Cart") });
        var items = await Items.ToListAsync();
        if (items.Count == 0) return RedirectToAction(nameof(Index));
        await ShowCheckoutSummary(items);
        ConfigurePayPalCheckout();
        var address = await db.Addresses.FirstOrDefaultAsync(a => a.UserId == UserId && a.IsDefault);
        var member = await db.Users.Where(u => u.UserId == UserId).Select(u => new { u.FullName, u.Phone }).SingleAsync();
        return CheckoutView(address is null ? new ShippingForm { Name = member.FullName, Phone = member.Phone ?? "" } : new ShippingForm
        {
            Name = address.RecipientName, Phone = address.Phone ?? "", Country = address.Country,
            City = address.City, Address = address.StreetAddress
        });
    }

    private ViewResult CheckoutView(ShippingForm model) => View("~/Views/Preview/checkout/checkout.cshtml", model);

    private async Task ShowCheckoutSummary(IReadOnlyList<CartItem> items)
    {
        ViewBag.Items = items;
        ViewBag.CartCount = items.Count;
        ViewBag.BuyerEmail = await db.Users.Where(u => u.UserId == UserId).Select(u => u.Email).SingleAsync();
    }

    private void ConfigurePayPalCheckout(string? orderId = null)
    {
        ViewBag.PayPalAvailable = payPal.IsConfigured;
        ViewBag.PayPalClientId = payPal.ClientId;
        ViewBag.PayPalCurrency = payPal.Currency;
        ViewBag.PayPalOrderId = orderId;
    }

    [HttpPost]
    public async Task<IActionResult> Checkout(ShippingForm form)
    {
        if (!CanPlaceMarketplaceOrders())
            return RedirectToAction("Login", "Account", new { returnUrl = Url.Action(nameof(Checkout), "Cart") });
        if (!ModelState.IsValid)
        {
            await ShowCheckoutSummary(await Items.ToListAsync());
            ConfigurePayPalCheckout();
            return CheckoutView(form);
        }
        if (string.Equals(form.PaymentMethod, "paypal", StringComparison.OrdinalIgnoreCase))
        {
            if (!payPal.IsConfigured)
            {
                ModelState.AddModelError(nameof(form.PaymentMethod), "PayPal is not configured yet. Choose cash on delivery or contact the administrator.");
                await ShowCheckoutSummary(await Items.ToListAsync());
                ConfigurePayPalCheckout();
                return CheckoutView(form);
            }

            var paypalItems = await Items.ToListAsync();
            if (paypalItems.Count == 0) return RedirectToAction(nameof(Index));
            var jodTotal = paypalItems.Sum(item => Commerce.Price(item.Listing) * item.Quantity);
            decimal paypalTotal;
            try { paypalTotal = payPal.ConvertFromPlanCurrency(jodTotal, "JOD"); }
            catch (InvalidOperationException ex)
            {
                ModelState.AddModelError(nameof(form.PaymentMethod), ex.Message);
                await ShowCheckoutSummary(paypalItems);
                ConfigurePayPalCheckout();
                return CheckoutView(form);
            }

            try
            {
                var checkoutId = Guid.NewGuid();
                var orderId = await payPal.CreateOrderAsync(checkoutId, paypalTotal, payPal.Currency,
                    "Stock Mind marketplace order", HttpContext.RequestAborted);
                HttpContext.Session.SetString(PendingPayPalCartSessionKey,
                    JsonSerializer.Serialize(new PendingPayPalCart(checkoutId, orderId, form, jodTotal,
                        paypalTotal, DateTime.UtcNow)));
                await ShowCheckoutSummary(paypalItems);
                ConfigurePayPalCheckout(orderId);
                return CheckoutView(form);
            }
            catch (HttpRequestException)
            {
                ModelState.AddModelError(nameof(form.PaymentMethod), "PayPal is temporarily unavailable. Choose cash on delivery or try again.");
                await ShowCheckoutSummary(paypalItems);
                ConfigurePayPalCheckout();
                return CheckoutView(form);
            }
        }
        if (!string.Equals(form.PaymentMethod, "cod", StringComparison.OrdinalIgnoreCase))
        {
            ModelState.AddModelError(nameof(form.PaymentMethod), "Choose a valid payment method.");
            await ShowCheckoutSummary(await Items.ToListAsync());
            ConfigurePayPalCheckout();
            return CheckoutView(form);
        }
        HttpContext.Session.Remove(PendingPayPalCartSessionKey);
        return await CompleteMarketplaceOrder(form, "cash_on_delivery", null);
    }

    [HttpPost]
    public async Task<IActionResult> PreparePayPal(ShippingForm form, CancellationToken cancellationToken)
    {
        if (!CanPlaceMarketplaceOrders())
            return Unauthorized(new { error = "Please sign in before starting PayPal checkout." });
        if (!ModelState.IsValid)
        {
            var validationError = ModelState.Values.SelectMany(value => value.Errors)
                .Select(error => error.ErrorMessage).FirstOrDefault(message => !string.IsNullOrWhiteSpace(message));
            return BadRequest(new { error = validationError ?? "Check your delivery details and try again." });
        }
        if (!payPal.IsConfigured)
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { error = "PayPal is not configured yet. Choose cash on delivery or contact the administrator." });

        var items = await Items.ToListAsync(cancellationToken);
        if (items.Count == 0) return Conflict(new { error = "Your cart is empty. Add an item before paying." });

        var jodTotal = items.Sum(item => Commerce.Price(item.Listing) * item.Quantity);
        decimal paypalTotal;
        try { paypalTotal = payPal.ConvertFromPlanCurrency(jodTotal, "JOD"); }
        catch (InvalidOperationException ex)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = ex.Message });
        }

        try
        {
            var checkoutId = Guid.NewGuid();
            var orderId = await payPal.CreateOrderAsync(checkoutId, paypalTotal, payPal.Currency,
                "Stock Mind marketplace order", cancellationToken);
            HttpContext.Session.SetString(PendingPayPalCartSessionKey,
                JsonSerializer.Serialize(new PendingPayPalCart(checkoutId, orderId, form, jodTotal,
                    paypalTotal, DateTime.UtcNow)));
            return Ok(new { orderId, currency = payPal.Currency });
        }
        catch (HttpRequestException)
        {
            return StatusCode(StatusCodes.Status502BadGateway,
                new { error = "PayPal is temporarily unavailable. Please try again shortly." });
        }
    }

    [HttpPost]
    public async Task<IActionResult> CapturePayPal(string orderId, CancellationToken cancellationToken)
    {
        if (!CanPlaceMarketplaceOrders())
            return Unauthorized(new { error = "Please sign in before confirming PayPal checkout." });
        if (!payPal.IsConfigured || string.IsNullOrWhiteSpace(orderId))
            return BadRequest(new { error = "PayPal checkout is not available." });

        var saved = HttpContext.Session.GetString(PendingPayPalCartSessionKey);
        PendingPayPalCart? pending;
        try { pending = saved is null ? null : JsonSerializer.Deserialize<PendingPayPalCart>(saved); }
        catch (JsonException) { pending = null; }
        if (pending is null || !string.Equals(pending.OrderId, orderId, StringComparison.Ordinal)
            || pending.CreatedAt < DateTime.UtcNow.AddMinutes(-30))
            return Conflict(new { error = "This PayPal checkout expired. Please start checkout again." });

        var items = await Items.ToListAsync(cancellationToken);
        var currentJodTotal = items.Sum(item => Commerce.Price(item.Listing) * item.Quantity);
        decimal expectedPayPalTotal;
        try { expectedPayPalTotal = payPal.ConvertFromPlanCurrency(currentJodTotal, "JOD"); }
        catch (InvalidOperationException)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { error = "PayPal exchange-rate configuration is missing." });
        }
        if (currentJodTotal != pending.JodTotal || expectedPayPalTotal != pending.PayPalTotal)
            return Conflict(new { error = "Your cart changed. Please start PayPal checkout again." });
        var currentIds = items.Select(item => item.ListingId).ToArray();
        var currentlyAvailable = await Commerce.Available(db).Where(listing => currentIds.Contains(listing.ListingId))
            .Select(listing => listing.ListingId).ToListAsync(cancellationToken);
        foreach (var item in items)
        {
            if (!currentlyAvailable.Contains(item.ListingId)
                || !await Commerce.CanFulfillAsync(db, item.Listing, item.Quantity))
                return Conflict(new { error = "Some items are no longer available. Please review your cart again." });
        }

        try
        {
            var capture = await payPal.CaptureOrderAsync(orderId, cancellationToken);
            if (!string.Equals(capture.Status, "COMPLETED", StringComparison.OrdinalIgnoreCase)
                || capture.Amount is null || capture.Amount.Value != expectedPayPalTotal
                || !string.Equals(capture.Currency, payPal.Currency, StringComparison.OrdinalIgnoreCase))
                return BadRequest(new { error = "PayPal did not confirm the expected amount. No order was placed." });

            var result = await CompleteMarketplaceOrder(pending.Form, "paypal", $"paypal:{orderId}:{capture.CaptureId}");
            HttpContext.Session.Remove(PendingPayPalCartSessionKey);

            // The PayPal button completes through fetch(). Returning an MVC redirect here
            // makes fetch follow the redirect and then try to parse the confirmation HTML
            // as JSON. Return the tracking URL explicitly so the buyer can continue the
            // purchase journey immediately after payment.
            if (result is RedirectToActionResult confirmation
                && string.Equals(confirmation.ActionName, "Confirmation", StringComparison.OrdinalIgnoreCase)
                && string.Equals(confirmation.ControllerName, "Orders", StringComparison.OrdinalIgnoreCase)
                && confirmation.RouteValues?.TryGetValue("id", out var confirmationId) == true)
            {
                var redirectUrl = Url.Action("Track", "Orders", new { id = confirmationId, payment = "confirmed" });
                return Ok(new { redirectUrl });
            }

            return result;
        }
        catch (HttpRequestException)
        {
            return StatusCode(StatusCodes.Status502BadGateway,
                new { error = "PayPal could not confirm the payment. Please try again shortly." });
        }
    }

    private async Task<IActionResult> CompleteMarketplaceOrder(ShippingForm form, string paymentMethod,
        string? providerReference)
    {
        await using var transaction = await Commerce.Lock(db);
        var items = await Items.OrderBy(i => i.ListingId).ToListAsync();
        if (items.Count == 0) return RedirectToAction(nameof(Index));

        var ids = items.Select(i => i.ListingId).ToArray();
        var available = await Commerce.Available(db).Where(l => ids.Contains(l.ListingId))
            .Select(l => l.ListingId).ToListAsync();
        var order = new Order
        {
            BuyerId = UserId, OrderNumber = "SM-" + Guid.NewGuid().ToString("N"),
            ShippingName = form.Name, ShippingPhone = form.Phone, ShippingCountry = form.Country,
            ShippingCity = form.City, ShippingAddress = form.Address, DeliveryNotes = form.DeliveryNotes?.Trim(), OrderStatus = "processing"
        };

        foreach (var item in items)
        {
            var listing = item.Listing;
            if (!available.Contains(item.ListingId) || !await Commerce.CanFulfillAsync(db, listing, item.Quantity)
                || User.IsInRole("seller") && listing.Product.Seller.UserId == UserId)
                return Notice("stock-changed", "Cart");

            var inventory = listing.Product.Inventory!;
            var unitsPerPurchase = Commerce.UnitsPerPurchase(listing);
            var allocations = await SellerLocationInventory.AllocateAsync(db, listing.Product.SellerId,
                listing.ProductId, item.Quantity, unitsPerPurchase, listing.FulfillmentLocationId);
            if (allocations is { Count: 0 }) return Notice("stock-changed", "Cart");
            if (SellerBundleStock.IsBundle(listing.Product)
                && !await SellerBundleStock.ConsumeAsync(db, listing, item.Quantity, order, HttpContext.RequestAborted))
                return Notice("stock-changed", "Cart");
            var fulfillment = allocations ?? [new FulfillmentAllocation(null, item.Quantity)];
            var units = item.Quantity * unitsPerPurchase;
            inventory.AvailableQuantity -= units;
            inventory.LastUpdated = DateTime.UtcNow;
            listing.ListingQuantity -= units;
            if (listing.ListingQuantity == 0) listing.Status = "sold";
            var price = Commerce.Price(listing);
            foreach (var allocation in fulfillment)
            {
                var total = price * allocation.PurchaseQuantity;
                order.Subtotal += total;
                order.OrderItems.Add(new OrderItem
                {
                    ListingId = listing.ListingId, SellerId = listing.Product.SellerId,
                    ProductNameSnapshot = listing.Product.ProductName, SellingMethodSnapshot = listing.SellingMethod,
                    Quantity = allocation.PurchaseQuantity,
                    UnitsPerLot = listing.SellingMethod == "whole_lot" ? listing.LotUnits : null,
                    UnitPrice = price, LineTotal = total, FulfilledLocationId = allocation.LocationId
                });
                db.InventoryMovements.Add(new InventoryMovement { Inventory = inventory, ReferenceOrder = order,
                    LocationId = allocation.LocationId, QuantityChange = -allocation.PurchaseQuantity * unitsPerPurchase,
                    MovementType = "sale", Reason = "Marketplace checkout" });
            }
        }

        // The platform's 30% commission is tracked against the seller after an eligible sale.
        // Buyers are charged only the product subtotal; delivery is confirmed separately.
        order.ServiceFee = 0m;
        order.GrandTotal = order.Subtotal;
        if (order.GrandTotal > 9_999_999_999.99m)
            return Notice("order-total-limit", "Cart");

        var payment = new Payment { UserId = UserId, Amount = order.GrandTotal,
            Currency = "JOD", PaymentMethod = paymentMethod,
            PaymentStatus = paymentMethod == "paypal" ? "paid" : "pending",
            ProviderReference = providerReference, PaidAt = paymentMethod == "paypal" ? DateTime.UtcNow : null };
        order.Payments.Add(payment);
        foreach (var seller in order.OrderItems.Select(i => i.SellerId).Distinct())
            order.Shipments.Add(new Shipment { SellerId = seller, ShipmentStatus = "processing",
                ShipmentEvents = [new ShipmentEvent { Status = "processing", EventDescription = "Order received" }] });
        foreach (var group in order.OrderItems.GroupBy(i => i.SellerId))
        {
            var sellerUserId = items.First(i => i.Listing.Product.SellerId == group.Key).Listing.Product.Seller.UserId;
            foreach (var body in SellerSaleNotifications.OrderMessages(order.OrderNumber, group.Select(i =>
                (i.ListingId, i.ProductNameSnapshot, Units: (long)i.Quantity * (i.UnitsPerLot ?? 1)))))
                db.Notifications.Add(new Notification
                {
                    UserId = sellerUserId, Title = "Product sold", NotificationType = "seller-sale", Body = body
                });
        }
        if (!await db.UserPreferences.AnyAsync(p => p.UserId == UserId && !p.OrderNotifications))
            db.Notifications.Add(new() { UserId = UserId, Title = "Order received",
                Body = $"Order {order.OrderNumber} is being processed.", NotificationType = "order" });
        var adminIds = await db.Users.Where(user => user.Role.RoleName == "admin" && user.AccountStatus == "active")
            .Select(user => user.UserId).ToListAsync();
        foreach (var adminId in adminIds)
            db.Notifications.Add(new() { UserId = adminId, Title = "New order needs a delivery estimate",
                Body = $"Set an estimated delivery date for order {order.OrderNumber}.", NotificationType = "order" });
        db.Orders.Add(order);
        db.CartItems.RemoveRange(items);
        await db.SaveChangesAsync();
        if (PaymentInvoices.IsIssued(payment))
        {
            await PaymentInvoices.QueueNotificationAsync(db, payment, order.BuyerId);
            await db.SaveChangesAsync();
        }
        await transaction.CommitAsync();
        return RedirectToAction("Confirmation", "Orders", new { id = order.OrderId });
    }

    internal static async Task ImportGuestCartAsync(StockMindDb db, ISession session, long userId, bool excludeOwnListings = false)
    {
        var lines = ReadGuestCart(session);
        if (lines.Count == 0) return;

        await using var transaction = await Commerce.Lock(db);
        var cart = await db.Carts.Include(candidate => candidate.CartItems)
            .SingleOrDefaultAsync(candidate => candidate.UserId == userId);
        if (cart is null)
        {
            cart = new Cart { UserId = userId };
            db.Carts.Add(cart);
        }

        foreach (var line in lines)
        {
            var listingQuery = Commerce.Available(db).Where(candidate => candidate.ListingId == line.ListingId);
            if (excludeOwnListings) listingQuery = listingQuery.Where(candidate => candidate.Product.Seller.UserId != userId);
            var listing = await listingQuery.SingleOrDefaultAsync();
            if (listing is null) continue;
            var existing = cart.CartItems.SingleOrDefault(item => item.ListingId == line.ListingId);
            var desired = line.Quantity + (existing?.Quantity ?? 0);
            if (!await Commerce.CanFulfillAsync(db, listing, desired)) continue;
            if (existing is null) cart.CartItems.Add(new CartItem { ListingId = line.ListingId, Quantity = desired });
            else existing.Quantity = desired;
        }

        cart.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        session.Remove(GuestCartSessionKey);
    }

    public static int GuestCartCount(ISession session) => ReadGuestCart(session).Count;

    internal static long[] GuestCartListingIds(ISession session) =>
        ReadGuestCart(session).Select(line => line.ListingId).ToArray();

    private bool CanPlaceMarketplaceOrders() => User.IsInRole("buyer") || User.IsInRole("seller");

    private static List<GuestCartLine> ReadGuestCart(ISession session)
    {
        try
        {
            return JsonSerializer.Deserialize<List<GuestCartLine>>(session.GetString(GuestCartSessionKey) ?? "[]") ?? [];
        }
        catch (JsonException) { return []; }
    }

    private static void WriteGuestCart(ISession session, List<GuestCartLine> lines)
    {
        if (lines.Count == 0) session.Remove(GuestCartSessionKey);
        else session.SetString(GuestCartSessionKey, JsonSerializer.Serialize(lines));
    }

    private sealed class GuestCartLine
    {
        public long ListingId { get; set; }
        public int Quantity { get; set; }
    }

    private sealed record PendingPayPalCart(Guid CheckoutId, string OrderId, ShippingForm Form,
        decimal JodTotal, decimal PayPalTotal, DateTime CreatedAt);
}






