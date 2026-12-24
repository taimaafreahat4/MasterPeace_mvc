using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StockMind.Data;
using StockMind.Models;
using StockMind.Models.Database;

namespace StockMind.Controllers;

[Authorize(Roles = "seller")]
public sealed class SellerLocationsController(StockMindDb db) : StockController
{
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var seller = await db.SellerProfiles.AsNoTracking().SingleOrDefaultAsync(s => s.UserId == UserId, cancellationToken);
        if (seller is null) return NotFound();
        if (seller.VerificationStatus != "approved") return RedirectToAction("Index", "Seller", new { notice = "seller-approval-required" });
        var locations = await db.SellerLocations.AsNoTracking().Where(l => l.SellerId == seller.SellerId)
            .OrderByDescending(l => l.IsPrimary).ThenBy(l => l.Name)
            .Select(l => new SellerLocationOption(l.LocationId, l.Name, l.City, l.IsPrimary, l.IsActive)).ToListAsync(cancellationToken);
        var products = await db.Products.AsNoTracking().Where(p => p.SellerId == seller.SellerId && p.Status != "archived")
            .OrderBy(p => p.ProductName)
            .Select(p => new SellerProductOption(p.ProductId, p.ProductName, p.Sku, p.CategoryId, p.Category.CategoryName))
            .ToListAsync(cancellationToken);
        var stock = await db.ProductLocationInventories.AsNoTracking()
            .Where(i => i.Location.SellerId == seller.SellerId)
            .OrderBy(i => i.Product.ProductName).ThenBy(i => i.Location.Name)
            .Select(i => new SellerLocationStockRow(i.ProductId, i.Product.ProductName, i.Product.Sku,
                i.LocationId, i.Location.Name, i.AvailableQuantity, i.ReservedQuantity, i.IncomingQuantity))
            .ToListAsync(cancellationToken);
        var form = new SellerLocationSetupForm
        {
            Name = string.IsNullOrWhiteSpace(seller.City) ? "Main location" : $"{seller.City} main location",
            City = seller.City, Country = seller.Country
        };
        return View(nameof(Index), new SellerLocationPageModel(locations, stock, products, form, locations.Count == 0));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create([Bind(Prefix = "Setup")] SellerLocationSetupForm form, CancellationToken cancellationToken)
    {
        var seller = await db.SellerProfiles.SingleOrDefaultAsync(s => s.UserId == UserId, cancellationToken);
        if (seller is null) return NotFound();
        if (seller.VerificationStatus != "approved") return RedirectToAction("Index", "Seller", new { notice = "seller-approval-required" });
        var count = await db.SellerLocations.CountAsync(l => l.SellerId == seller.SellerId, cancellationToken);
        if (count >= 10) ModelState.AddModelError("", "You can configure up to 10 active and inactive locations.");
        if (count > 0 && !string.IsNullOrWhiteSpace(form.SecondLocationName))
            ModelState.AddModelError("Setup.SecondLocationName", "Add extra locations one at a time below.");
        if (!ModelState.IsValid) return await Index(cancellationToken);

        await using var transaction = await Commerce.Lock(db);
        var primary = new SellerLocation
        {
            SellerId = seller.SellerId, Name = form.Name.Trim(), City = Clean(form.City),
            Country = Clean(form.Country), Address = Clean(form.Address), IsPrimary = count == 0,
            IsActive = true, CreatedAt = DateTime.UtcNow
        };
        db.SellerLocations.Add(primary);
        await db.SaveChangesAsync(cancellationToken);

        if (count == 0)
        {
            var inventory = await db.Inventories.Where(i => i.Product.SellerId == seller.SellerId)
                .ToListAsync(cancellationToken);
            foreach (var item in inventory)
                db.ProductLocationInventories.Add(new ProductLocationInventory
                {
                    ProductId = item.ProductId, LocationId = primary.LocationId,
                    AvailableQuantity = Math.Max(0, item.AvailableQuantity),
                    ReservedQuantity = Math.Max(0, item.ReservedQuantity), IncomingQuantity = 0,
                    LastUpdated = DateTime.UtcNow
                });
            if (!string.IsNullOrWhiteSpace(form.SecondLocationName))
                db.SellerLocations.Add(new SellerLocation
                {
                    SellerId = seller.SellerId, Name = form.SecondLocationName.Trim(), City = Clean(form.SecondCity),
                    Country = Clean(form.Country), IsPrimary = false, IsActive = true, CreatedAt = DateTime.UtcNow
                });
            await db.SaveChangesAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Add([Bind(Prefix = "Setup")] SellerLocationSetupForm form, CancellationToken cancellationToken)
    {
        var seller = await db.SellerProfiles.SingleOrDefaultAsync(s => s.UserId == UserId, cancellationToken);
        if (seller is null) return NotFound();
        if (seller.VerificationStatus != "approved") return RedirectToAction("Index", "Seller", new { notice = "seller-approval-required" });
        var count = await db.SellerLocations.CountAsync(l => l.SellerId == seller.SellerId, cancellationToken);
        if (count == 0 || count >= 10) return RedirectToAction(nameof(Index));
        if (!ModelState.IsValid) return await Index(cancellationToken);
        await using var transaction = await Commerce.Lock(db);
        db.SellerLocations.Add(new SellerLocation
        {
            SellerId = seller.SellerId, Name = form.Name.Trim(), City = Clean(form.City),
            Country = Clean(form.Country), Address = Clean(form.Address), IsActive = true, CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateStock(long productId, long locationId, int available,
        int reserved, int incoming, CancellationToken cancellationToken)
    {
        if (available < 0) ModelState.AddModelError(nameof(available), "Enter a value of at least 0.");
        if (reserved < 0) ModelState.AddModelError(nameof(reserved), "Enter a value of at least 0.");
        else if (reserved > available) ModelState.AddModelError(nameof(reserved), "Reserved quantity cannot exceed available quantity.");
        if (incoming < 0) ModelState.AddModelError(nameof(incoming), "Enter a value of at least 0.");
        if (!ModelState.IsValid) return await Index(cancellationToken);
        var seller = await db.SellerProfiles.AsNoTracking().SingleOrDefaultAsync(s => s.UserId == UserId, cancellationToken);
        if (seller is null || seller.VerificationStatus != "approved") return Forbid();
        await using var transaction = await Commerce.Lock(db);
        var location = await db.SellerLocations.SingleOrDefaultAsync(l => l.LocationId == locationId
            && l.SellerId == seller.SellerId && l.IsActive, cancellationToken);
        var product = await db.Products.Include(p => p.Inventory).SingleOrDefaultAsync(p => p.ProductId == productId
            && p.SellerId == seller.SellerId && p.Status != "archived", cancellationToken);
        if (location is null || product is null) return NotFound();
        if (SellerBundleStock.IsBundle(product)) return RedirectToAction("Center", "Surplus");
        var activeBundles = await db.SellerBundleDrafts.Where(d => d.SellerId == seller.SellerId
            && d.LocationId == locationId && (d.Status == "draft" || d.Status == "submitted")
            && (d.ProductId == productId || d.ComplementProductId == productId)).ToListAsync(cancellationToken);
        var bundleReserved = activeBundles.Sum(d => (long)d.Quantity
            * (d.ProductId == productId ? d.ProductUnitsPerBundle : d.ComplementUnitsPerBundle));
        if (reserved < bundleReserved) return Conflict("Cancel the relevant bundles before releasing their stock.");
        var row = await db.ProductLocationInventories.SingleOrDefaultAsync(i => i.ProductId == productId
            && i.LocationId == locationId, cancellationToken);
        var oldAvailable = row?.AvailableQuantity ?? 0;
        var oldReserved = row?.ReservedQuantity ?? 0;
        if (row is null)
            db.ProductLocationInventories.Add(row = new ProductLocationInventory
            { ProductId = productId, LocationId = locationId, LastUpdated = DateTime.UtcNow });
        row.AvailableQuantity = available;
        row.ReservedQuantity = reserved;
        row.IncomingQuantity = incoming;
        row.LastUpdated = DateTime.UtcNow;
        product.Inventory ??= new Inventory { ProductId = productId, LastUpdated = DateTime.UtcNow };
        var allRows = await db.ProductLocationInventories.Where(i => i.ProductId == productId && i.Location.SellerId == seller.SellerId
            && i.Location.IsActive).ToListAsync(cancellationToken);
        var totalAvailable = allRows.Sum(i => i.ProductLocationInventoryId == row.ProductLocationInventoryId ? available : i.AvailableQuantity);
        var totalReserved = allRows.Sum(i => i.ProductLocationInventoryId == row.ProductLocationInventoryId ? reserved : i.ReservedQuantity);
        if (row.ProductLocationInventoryId == 0)
        {
            totalAvailable += available;
            totalReserved += reserved;
        }
        product.Inventory.AvailableQuantity = totalAvailable;
        product.Inventory.ReservedQuantity = totalReserved;
        product.Inventory.LastUpdated = DateTime.UtcNow;
        db.InventoryMovements.Add(new InventoryMovement
        {
            Inventory = product.Inventory, LocationId = locationId,
            MovementType = "location_adjustment", QuantityChange = available - oldAvailable,
            Reason = $"Location stock update; reserved change {reserved - oldReserved}; incoming {incoming}"
        });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return RedirectToAction(nameof(Index));
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
