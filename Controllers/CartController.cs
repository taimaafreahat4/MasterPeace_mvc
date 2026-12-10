using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using StockMind.Data;
using StockMind.Models;
using StockMind.Models.Database;

namespace StockMind.Controllers;

public sealed class CartController(StockMindDb db) : StockController
{
    private const string GuestCartSessionKey = "StockMind.GuestCart.Items";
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
            return View("~/Views/Preview/cart/cart.cshtml", buyerItems);
        }

        ViewBag.IsGuest = true;
        var lines = ReadGuestCart(HttpContext.Session);
        ViewBag.CartCount = lines.Count;
        if (lines.Count == 0) return View("~/Views/Preview/cart/cart.cshtml", Array.Empty<CartItem>());

        var ids = lines.Select(line => line.ListingId).Distinct().ToArray();
        var listings = await Commerce.Available(db).Where(listing => ids.Contains(listing.ListingId))
            .Include(listing => listing.Product.Inventory)
            .Include(listing => listing.Product.Category).Include(listing => listing.Product.Seller)
            .Include(listing => listing.Product.ProductImages.Where(image => image.IsPrimary))
            .ToDictionaryAsync(listing => listing.ListingId);
        var guestItems = lines.Where(line => listings.ContainsKey(line.ListingId))
            .Select(line => new CartItem { ListingId = line.ListingId, Quantity = line.Quantity, Listing = listings[line.ListingId] })
            .ToList();
        return View("~/Views/Preview/cart/cart.cshtml", guestItems);
    }

    [HttpPost]
    public async Task<IActionResult> Set(long id, int quantity, bool add = false, bool checkout = false, string? returnUrl = null)
    {
        if (!ModelState.IsValid || quantity < 0 || quantity > 100000) return BadRequest();
        var ajaxAdd = add && string.Equals(Request.Headers["X-Requested-With"], "XMLHttpRequest", StringComparison.OrdinalIgnoreCase);

        if (!User.IsInRole("buyer") && !User.IsInRole("seller"))
        {
            var guestLines = ReadGuestCart(HttpContext.Session);
            var existingGuestLine = guestLines.SingleOrDefault(line => line.ListingId == id);
            if (quantity == 0)
            {
                guestLines.RemoveAll(line => line.ListingId == id);
            }
            else
            {
                var listingQuery = Commerce.Available(db).Where(candidate => candidate.ListingId == id);
                if (User.IsInRole("seller")) listingQuery = listingQuery.Where(candidate => candidate.Product.Seller.UserId != UserId);
                var listing = await listingQuery.SingleOrDefaultAsync();
                var desired = quantity + (add ? existingGuestLine?.Quantity ?? 0 : 0);
                if (listing is null || !await Commerce.CanFulfillAsync(db, listing, desired))
                {
                    if (ajaxAdd) return StatusCode(StatusCodes.Status409Conflict, new { success = false, message = "This quantity is no longer available." });
                    return Notice("quantity-unavailable", "Cart");
                }
                if (existingGuestLine is null) guestLines.Add(new GuestCartLine { ListingId = id, Quantity = desired });
                else existingGuestLine.Quantity = desired;
            }
            WriteGuestCart(HttpContext.Session, guestLines);
            if (ajaxAdd) return Json(new { success = true, cartCount = guestLines.Count });
            if (add && Url.IsLocalUrl(returnUrl)) return LocalRedirect(returnUrl!);
            return RedirectToAction(nameof(Index));
        }

        if (!CanPlaceMarketplaceOrders()) return RedirectToAction("Denied", "Account");
        await using var transaction = await Commerce.Lock(db);
        var item = await Items.SingleOrDefaultAsync(i => i.ListingId == id);
        if (quantity == 0)
        {
            if (item is not null) db.CartItems.Remove(item);
        }
        else
        {
            var listingQuery = Commerce.Available(db).Where(candidate => candidate.ListingId == id);
            if (User.IsInRole("seller")) listingQuery = listingQuery.Where(candidate => candidate.Product.Seller.UserId != UserId);
            var listing = await listingQuery.SingleOrDefaultAsync();
            var desired = quantity + (add || checkout ? item?.Quantity ?? 0 : 0);
            if (listing is null || !await Commerce.CanFulfillAsync(db, listing, desired))
            {
                if (ajaxAdd) return StatusCode(StatusCodes.Status409Conflict, new { success = false, message = "This quantity is no longer available." });
                return Notice("quantity-unavailable", "Cart");
            }

            if (item is null)
            {
                var cart = await db.Carts.SingleOrDefaultAsync(c => c.UserId == UserId);
                if (cart is null)
                {
                    cart = new Cart { UserId = UserId };
                    db.Carts.Add(cart);
                }
                db.CartItems.Add(new CartItem { Cart = cart, ListingId = id, Quantity = desired });
                cart.UpdatedAt = DateTime.UtcNow;
            }
            else item.Quantity = desired;
        }
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        if (ajaxAdd)
        {
            var cartCount = await db.CartItems.CountAsync(cartItem => cartItem.Cart.UserId == UserId);
            return Json(new { success = true, cartCount });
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
    [HttpPost]
    public async Task<IActionResult> Checkout(ShippingForm form)
    {
        if (!CanPlaceMarketplaceOrders())
            return RedirectToAction("Login", "Account", new { returnUrl = Url.Action(nameof(Checkout), "Cart") });
        if (!ModelState.IsValid)
        {
            await ShowCheckoutSummary(await Items.ToListAsync());
            return CheckoutView(form);
        }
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

        order.Payments.Add(new Payment { UserId = UserId, Amount = order.GrandTotal,
            Currency = "JOD", PaymentMethod = "cash_on_delivery", PaymentStatus = "pending" });
        foreach (var seller in order.OrderItems.Select(i => i.SellerId).Distinct())
            order.Shipments.Add(new Shipment { SellerId = seller, ShipmentStatus = "processing",
                ShipmentEvents = [new ShipmentEvent { Status = "processing", EventDescription = "Order received" }] });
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
}






