using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StockMind.Data;
using StockMind.Models;
using StockMind.Models.Database;
using StockMind.Services;

namespace StockMind.Controllers;

[Authorize(Roles = "seller")]
public sealed class SurplusController(StockMindDb db, IWebHostEnvironment environment,
    SellerAiContextService aiContext, LocalSellerAiService ai, DemandForecastService forecasts) : StockController
{
    private sealed record SalesSlice(long ProductId, long? FulfilledLocationId, long Units);
    private IQueryable<RecommendationAnalysis> Mine => db.RecommendationAnalyses.AsNoTracking().Where(r => r.Seller.UserId == UserId);
    private IQueryable<Product> Products => db.Products.AsNoTracking().Where(p => p.Seller.UserId == UserId && p.Status != "archived");

    [HttpGet]
    public async Task<IActionResult> Center(long? productId, long? locationId, CancellationToken cancellationToken)
    {
        if (!await IsApprovedSeller(cancellationToken)) return RedirectToAction("Index", "Seller", new { notice = "seller-approval-required" });
        var sellerId = await SellerSubscriptions.SellerId(db, UserId, cancellationToken);
        var products = await db.Products.AsNoTracking().Where(p => p.SellerId == sellerId && p.Status != "archived")
            .OrderBy(p => p.ProductName).Select(p => new SellerProductOption(p.ProductId, p.ProductName, p.Sku,
                p.CategoryId, p.Category.CategoryName)).ToListAsync(cancellationToken);
        var locations = await db.SellerLocations.AsNoTracking().Where(l => l.SellerId == sellerId && l.IsActive)
            .OrderByDescending(l => l.IsPrimary).ThenBy(l => l.Name)
            .Select(l => new SellerLocationOption(l.LocationId, l.Name, l.City, l.IsPrimary, l.IsActive)).ToListAsync(cancellationToken);
        if (locationId is long requestedLocation && !locations.Any(l => l.LocationId == requestedLocation)) return NotFound();
        var sourceLocationId = locationId ?? locations.FirstOrDefault(l => l.IsPrimary)?.LocationId ?? locations.FirstOrDefault()?.LocationId;
        if (productId is null) productId = products.FirstOrDefault()?.ProductId;
        if (productId is long requestedProduct && !products.Any(p => p.ProductId == requestedProduct)) return NotFound();

        var productIds = products.Select(p => p.ProductId).ToArray();
        var inventories = await db.Products.AsNoTracking().Where(p => productIds.Contains(p.ProductId))
            .Select(p => new { p.ProductId, Available = p.Inventory == null ? 0 : p.Inventory.AvailableQuantity,
                Reserved = p.Inventory == null ? 0 : p.Inventory.ReservedQuantity }).ToListAsync(cancellationToken);
        var stockRows = await db.ProductLocationInventories.AsNoTracking()
            .Where(i => productIds.Contains(i.ProductId) && i.Location.SellerId == sellerId)
            .Select(i => new { i.ProductId, i.LocationId, i.Location.Name, i.Location.IsActive,
                i.AvailableQuantity, i.ReservedQuantity, i.IncomingQuantity }).ToListAsync(cancellationToken);
        var cutoff = DateTime.UtcNow.AddDays(-30);
        var saleRows = productIds.Length == 0 ? new List<SalesSlice>() : await db.OrderItems.AsNoTracking()
            .Where(i => i.SellerId == sellerId && i.Order.OrderStatus == "delivered"
                && i.Order.CreatedAt >= cutoff && productIds.Contains(i.Listing.ProductId))
            .Select(i => new SalesSlice(i.Listing.ProductId, i.FulfilledLocationId, (long)i.Quantity * (i.UnitsPerLot ?? 1)))
            .ToListAsync(cancellationToken);
        var summaries = products.Select(p =>
        {
            var rows = stockRows.Where(s => s.ProductId == p.ProductId).ToList();
            var legacy = inventories.SingleOrDefault(i => i.ProductId == p.ProductId);
            var available = rows.Count == 0 ? legacy?.Available ?? 0 : rows.Where(r => r.IsActive).Sum(r => r.AvailableQuantity);
            var reserved = rows.Count == 0 ? legacy?.Reserved ?? 0 : rows.Where(r => r.IsActive).Sum(r => r.ReservedQuantity);
            var incoming = rows.Where(r => r.IsActive).Sum(r => r.IncomingQuantity);
            var sales = saleRows.Where(s => s.ProductId == p.ProductId).Sum(s => Math.Max(0, s.Units));
            return new RecommendationInventoryItem(p.ProductId, p.Name, p.Sku, available, reserved, incoming,
                saleRows.Any(s => s.ProductId == p.ProductId) ? (int)Math.Min(int.MaxValue, sales) : null,
                sales > 0 ? (int)Math.Min(int.MaxValue, sales) : null,
                sales > 0 ? "Delivered Stock Mind sales · last 30 days" : "No product-specific delivered sales recorded");
        }).ToList();

        DemandForecastReport? forecast = null;
        var sourceReserve = 0;
        var transferQuantity = 0;
        long? transferTargetId = null;
        string? transferReason = null;
        var bundleOptions = new List<SellerComplementOption>();
        var bundleQuantity = 0;
        var bulkQuantity = 0;
        if (productId is long selectedProductId)
        {
            forecast = await forecasts.BuildAsync(sellerId, selectedProductId, sourceLocationId, 30, cancellationToken);
            var source = forecast?.Locations.FirstOrDefault(l => l.LocationId == sourceLocationId);
            var sourceAvailable = sourceLocationId is null ? forecast?.Available ?? 0 : source?.Available ?? 0;
            var sourceReserved = sourceLocationId is null ? forecast?.Reserved ?? 0 : source?.Reserved ?? 0;
            var sourceFree = Math.Max(0, sourceAvailable - sourceReserved);
            var sourceSales = source?.SalesLast30Days;
            sourceReserve = forecast?.HasSalesEvidence == true && sourceSales is int recorded
                ? Math.Min(sourceFree, (int)Math.Ceiling(recorded * 1.2d)) : sourceFree;

            if (sourceLocationId is long sourceId && source is not null && forecast?.HasSalesEvidence == true && sourceSales is int sourceUnits)
            {
                var sourceSurplus = Math.Max(0, sourceFree - sourceReserve);
                foreach (var target in forecast.Locations.Where(l => l.LocationId is long targetId && targetId != sourceId))
                {
                    if (target.SalesLast30Days is not int targetSales || targetSales <= 0) continue;
                    var targetFree = Math.Max(0, target.Available - target.Reserved);
                    var shortage = Math.Max(0, targetSales - targetFree - target.Incoming);
                    var proposed = Math.Min(20, Math.Min(sourceSurplus, shortage));
                    if (proposed <= 0) continue;
                    transferQuantity = proposed;
                    transferTargetId = target.LocationId;
                    transferReason = $"{source.LocationName} has {sourceUnits:N0} delivered sales and {sourceFree:N0} free units; {target.LocationName} has {targetFree:N0} free units against {targetSales:N0} delivered sales in the last 30 days.";
                    break;
                }
            }

            var pairings = await db.SellerProductComplements.AsNoTracking()
                .Where(c => c.SellerId == sellerId && c.ProductId == selectedProductId && c.IsActive
                    && c.ComplementProduct.SellerId == sellerId && c.ComplementProduct.Status != "archived")
                .Include(c => c.ComplementProduct).ToListAsync(cancellationToken);
            var freeForBundleProduct = Math.Max(0, sourceFree - transferQuantity - sourceReserve);
            var chosenBundleAllocation = 0;
            foreach (var pair in pairings)
            {
                var companion = stockRows.FirstOrDefault(r => r.ProductId == pair.ComplementProductId && r.LocationId == sourceLocationId && r.IsActive);
                var companionFree = companion is null ? 0 : Math.Max(0, companion.AvailableQuantity - companion.ReservedQuantity);
                var mainCapacity = freeForBundleProduct / pair.ProductUnitsPerBundle;
                var companionCapacity = companionFree / pair.ComplementUnitsPerBundle;
                var suggested = Math.Min(12, Math.Min(mainCapacity, companionCapacity));
                var companionSales = saleRows.Where(s => s.ProductId == pair.ComplementProductId
                    && s.FulfilledLocationId == sourceLocationId).Sum(s => Math.Max(0, s.Units));
                bundleOptions.Add(new SellerComplementOption(pair.ComplementId, pair.ComplementProductId,
                    pair.ComplementProduct.ProductName, pair.ProductUnitsPerBundle, pair.ComplementUnitsPerBundle,
                    pair.ConfirmedReason, companion?.AvailableQuantity ?? 0, companion?.ReservedQuantity ?? 0,
                    suggested, companionSales > 0 ? (int)Math.Min(int.MaxValue, companionSales) : null));
                if (chosenBundleAllocation == 0 && suggested > 0)
                {
                    bundleQuantity = suggested;
                    chosenBundleAllocation = suggested * pair.ProductUnitsPerBundle;
                }
            }
            bulkQuantity = Math.Max(0, freeForBundleProduct - chosenBundleAllocation);
        }

        var drafts = await db.SellerBundleDrafts.AsNoTracking()
            .Where(d => d.SellerId == sellerId && d.Status == "draft")
            .Include(d => d.Product).Include(d => d.ComplementProduct).Include(d => d.Location)
            .OrderByDescending(d => d.CreatedAt)
            .Select(d => new SellerBundleDraftOption(d.BundleDraftId, d.Product.ProductName,
                d.ComplementProduct.ProductName, d.Location.Name, d.Quantity, d.BundlePrice,
                d.ProductUnitsPerBundle, d.ComplementUnitsPerBundle, d.Status))
            .ToListAsync(cancellationToken);
        return View(new RecommendationCenterPageModel(summaries, products, locations, bundleOptions, drafts,
            productId, sourceLocationId, forecast, sourceReserve, transferQuantity, transferTargetId,
            transferReason, bundleQuantity, bulkQuantity, locations.Count > 0));
    }

    [HttpGet]
    public async Task<IActionResult> Complements(CancellationToken cancellationToken)
    {
        var sellerId = await ApprovedSellerId(cancellationToken);
        if (sellerId is null) return RedirectToAction("Index", "Seller", new { notice = "seller-approval-required" });
        var products = await db.Products.AsNoTracking().Where(p => p.SellerId == sellerId && p.Status != "archived")
            .OrderBy(p => p.ProductName).Select(p => new SellerProductOption(p.ProductId, p.ProductName, p.Sku,
                p.CategoryId, p.Category.CategoryName)).ToListAsync(cancellationToken);
        var pairs = await db.SellerProductComplements.AsNoTracking().Where(c => c.SellerId == sellerId)
            .Include(c => c.Product).Include(c => c.ComplementProduct).OrderByDescending(c => c.IsActive)
            .ThenBy(c => c.Product.ProductName).ToListAsync(cancellationToken);
        return View(new SellerProductComplementsPage(products, pairs, new SellerProductComplementForm()));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveComplement([Bind(Prefix = "Form")] SellerProductComplementForm form, CancellationToken cancellationToken)
    {
        var sellerId = await ApprovedSellerId(cancellationToken);
        if (sellerId is null) return Forbid();
        if (form.ProductId == form.ComplementProductId)
            ModelState.AddModelError(nameof(form.ComplementProductId), "Choose a different product as the bundle companion.");
        var products = await db.Products.Where(p => p.SellerId == sellerId && p.Status != "archived"
            && (p.ProductId == form.ProductId || p.ProductId == form.ComplementProductId)).ToListAsync(cancellationToken);
        if (products.Count != 2) return NotFound();
        if (!ModelState.IsValid)
        {
            var pageProducts = await db.Products.AsNoTracking().Where(p => p.SellerId == sellerId && p.Status != "archived")
                .OrderBy(p => p.ProductName).Select(p => new SellerProductOption(p.ProductId, p.ProductName, p.Sku,
                    p.CategoryId, p.Category.CategoryName)).ToListAsync(cancellationToken);
            var pairs = await db.SellerProductComplements.AsNoTracking().Where(c => c.SellerId == sellerId)
                .Include(c => c.Product).Include(c => c.ComplementProduct).ToListAsync(cancellationToken);
            return View("Complements", new SellerProductComplementsPage(pageProducts, pairs, form));
        }

        var pair = await db.SellerProductComplements.SingleOrDefaultAsync(c => c.SellerId == sellerId
            && c.ProductId == form.ProductId && c.ComplementProductId == form.ComplementProductId, cancellationToken);
        if (pair is null)
        {
            pair = new SellerProductComplement { SellerId = sellerId.Value, ProductId = form.ProductId,
                ComplementProductId = form.ComplementProductId };
            db.SellerProductComplements.Add(pair);
        }
        pair.ProductUnitsPerBundle = form.ProductUnitsPerBundle;
        pair.ComplementUnitsPerBundle = form.ComplementUnitsPerBundle;
        pair.ConfirmedReason = form.ConfirmedReason.Trim();
        pair.IsActive = true;
        pair.CreatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return RedirectToAction(nameof(Complements));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoveComplement(long id, CancellationToken cancellationToken)
    {
        var sellerId = await ApprovedSellerId(cancellationToken);
        if (sellerId is null) return Forbid();
        var pair = await db.SellerProductComplements.SingleOrDefaultAsync(c => c.ComplementId == id
            && c.SellerId == sellerId, cancellationToken);
        if (pair is null) return NotFound();
        pair.IsActive = false;
        await db.SaveChangesAsync(cancellationToken);
        return RedirectToAction(nameof(Complements));
    }

    [HttpGet]
    public async Task<IActionResult> ReviewTransfer(long productId, long sourceLocationId, long targetLocationId,
        int quantity, CancellationToken cancellationToken)
    {
        var sellerId = await ApprovedSellerId(cancellationToken);
        if (sellerId is null) return RedirectToAction("Index", "Seller", new { notice = "seller-approval-required" });
        var product = await db.Products.AsNoTracking().SingleOrDefaultAsync(p => p.ProductId == productId
            && p.SellerId == sellerId && p.Status != "archived", cancellationToken);
        var locations = await db.SellerLocations.AsNoTracking().Where(l => l.SellerId == sellerId && l.IsActive
            && (l.LocationId == sourceLocationId || l.LocationId == targetLocationId)).ToListAsync(cancellationToken);
        if (product is null || sourceLocationId == targetLocationId || locations.Count != 2) return NotFound();
        if (quantity <= 0) return BadRequest("Transfer quantity must be positive.");
        var source = locations.Single(l => l.LocationId == sourceLocationId);
        var target = locations.Single(l => l.LocationId == targetLocationId);
        var stock = await db.ProductLocationInventories.AsNoTracking().Where(i => i.ProductId == productId
            && (i.LocationId == sourceLocationId || i.LocationId == targetLocationId))
            .ToDictionaryAsync(i => i.LocationId, cancellationToken);
        var sourceRow = stock.GetValueOrDefault(sourceLocationId);
        var targetRow = stock.GetValueOrDefault(targetLocationId);
        var page = new TransferReviewPage(product.ProductName, source.Name, target.Name,
            sourceRow?.AvailableQuantity ?? 0, sourceRow?.ReservedQuantity ?? 0,
            targetRow?.AvailableQuantity ?? 0, targetRow?.ReservedQuantity ?? 0,
            new TransferReviewForm { ProductId = productId, SourceLocationId = sourceLocationId,
                TargetLocationId = targetLocationId, Quantity = quantity });
        return View(page);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmTransfer([Bind(Prefix = "Form")] TransferReviewForm form, CancellationToken cancellationToken)
    {
        var sellerId = await ApprovedSellerId(cancellationToken);
        if (sellerId is null) return Forbid();
        if (form.Quantity <= 0 || form.SourceLocationId == form.TargetLocationId) return BadRequest();
        await using var transaction = await Commerce.Lock(db);
        var product = await db.Products.Include(p => p.Inventory).SingleOrDefaultAsync(p => p.ProductId == form.ProductId
            && p.SellerId == sellerId && p.Status != "archived", cancellationToken);
        var locations = await db.SellerLocations.Where(l => l.SellerId == sellerId && l.IsActive
            && (l.LocationId == form.SourceLocationId || l.LocationId == form.TargetLocationId)).ToListAsync(cancellationToken);
        if (product is null || locations.Count != 2) return NotFound();
        var source = await db.ProductLocationInventories.SingleOrDefaultAsync(i => i.ProductId == form.ProductId
            && i.LocationId == form.SourceLocationId, cancellationToken);
        if (source is null || source.AvailableQuantity - source.ReservedQuantity < form.Quantity)
            return Conflict("The source location no longer has enough unreserved stock. Review the transfer again.");
        var evidenceStart = DateTime.UtcNow.AddDays(-30);
        var salesByLocation = await db.OrderItems.AsNoTracking().Where(i => i.SellerId == sellerId
                && i.Listing.ProductId == form.ProductId && i.Order.OrderStatus == "delivered"
                && i.Order.CreatedAt >= evidenceStart
                && (i.FulfilledLocationId == form.SourceLocationId || i.FulfilledLocationId == form.TargetLocationId))
            .GroupBy(i => i.FulfilledLocationId)
            .Select(g => new { LocationId = g.Key, Units = g.Sum(i => (long)i.Quantity * (i.UnitsPerLot ?? 1)) })
            .ToDictionaryAsync(g => g.LocationId!.Value, g => g.Units, cancellationToken);
        var sourceSales = salesByLocation.GetValueOrDefault(form.SourceLocationId);
        var targetSales = salesByLocation.GetValueOrDefault(form.TargetLocationId);
        var safeSourceReserve = sourceSales > 0 ? (long)Math.Ceiling(sourceSales * 1.2d) : 0;
        var sourceFree = (long)source.AvailableQuantity - source.ReservedQuantity;
        var target = await db.ProductLocationInventories.SingleOrDefaultAsync(i => i.ProductId == form.ProductId
            && i.LocationId == form.TargetLocationId, cancellationToken);
        var targetFree = target is null ? 0L : (long)target.AvailableQuantity - target.ReservedQuantity;
        var targetIncoming = target?.IncomingQuantity ?? 0;
        var targetShortage = targetSales > 0 ? Math.Max(0, targetSales - targetFree - targetIncoming) : 0;
        var safeTransferLimit = Math.Min(20L, Math.Min(Math.Max(0, sourceFree - safeSourceReserve), targetShortage));
        if (sourceSales <= 0 || targetSales <= 0 || form.Quantity > safeTransferLimit)
            return Conflict("This transfer is no longer supported by recorded sales and stock levels. No stock was moved.");
        if (target is null)
        {
            target = new ProductLocationInventory { ProductId = form.ProductId, LocationId = form.TargetLocationId };
            db.ProductLocationInventories.Add(target);
        }
        source.AvailableQuantity -= form.Quantity;
        source.LastUpdated = target.LastUpdated = DateTime.UtcNow;
        target.AvailableQuantity = checked(target.AvailableQuantity + form.Quantity);
        product!.Inventory ??= new Inventory { ProductId = product.ProductId, LastUpdated = DateTime.UtcNow };
        var reason = $"Seller-approved transfer: {locations.Single(l => l.LocationId == form.SourceLocationId).Name} to {locations.Single(l => l.LocationId == form.TargetLocationId).Name}.";
        db.InventoryMovements.AddRange(
            new InventoryMovement { Inventory = product.Inventory, LocationId = form.SourceLocationId, MovementType = "location_transfer_out", QuantityChange = -form.Quantity, Reason = reason, CreatedAt = DateTime.UtcNow },
            new InventoryMovement { Inventory = product.Inventory, LocationId = form.TargetLocationId, MovementType = "location_transfer_in", QuantityChange = form.Quantity, Reason = reason, CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return RedirectToAction(nameof(Center), new { productId = form.ProductId, locationId = form.TargetLocationId });
    }

    [HttpGet]
    public async Task<IActionResult> ReviewBundle(long complementId, long locationId, int quantity, decimal? price,
        CancellationToken cancellationToken)
    {
        var sellerId = await ApprovedSellerId(cancellationToken);
        if (sellerId is null) return RedirectToAction("Index", "Seller", new { notice = "seller-approval-required" });
        var pair = await db.SellerProductComplements.AsNoTracking().Include(c => c.Product).Include(c => c.ComplementProduct)
            .SingleOrDefaultAsync(c => c.ComplementId == complementId && c.SellerId == sellerId && c.IsActive, cancellationToken);
        var location = await db.SellerLocations.AsNoTracking().SingleOrDefaultAsync(l => l.LocationId == locationId
            && l.SellerId == sellerId && l.IsActive, cancellationToken);
        if (pair is null || location is null) return NotFound();
        var stocks = await db.ProductLocationInventories.AsNoTracking().Where(i => i.LocationId == locationId
            && (i.ProductId == pair.ProductId || i.ProductId == pair.ComplementProductId))
            .ToDictionaryAsync(i => i.ProductId, cancellationToken);
        var productStock = stocks.GetValueOrDefault(pair.ProductId);
        var companionStock = stocks.GetValueOrDefault(pair.ComplementProductId);
        var invCosts = await db.Inventories.AsNoTracking().Where(i => i.ProductId == pair.ProductId || i.ProductId == pair.ComplementProductId)
            .ToDictionaryAsync(i => i.ProductId, i => i.UnitCost ?? 0m, cancellationToken);
        var cost = invCosts.GetValueOrDefault(pair.ProductId) * pair.ProductUnitsPerBundle
            + invCosts.GetValueOrDefault(pair.ComplementProductId) * pair.ComplementUnitsPerBundle;
        return View(new BundleReviewPage(pair.Product.ProductName, pair.ComplementProduct.ProductName, location.Name,
            productStock?.AvailableQuantity ?? 0, productStock?.ReservedQuantity ?? 0,
            companionStock?.AvailableQuantity ?? 0, companionStock?.ReservedQuantity ?? 0,
            pair.ProductUnitsPerBundle, pair.ComplementUnitsPerBundle, pair.ConfirmedReason, cost,
            new BundleReviewForm { ComplementId = complementId, LocationId = locationId,
                Quantity = Math.Max(1, quantity), BundlePrice = price is > 0 ? price.Value : Math.Max(0.01m, cost) }));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmBundle([Bind(Prefix = "Form")] BundleReviewForm form, CancellationToken cancellationToken)
    {
        var sellerId = await ApprovedSellerId(cancellationToken);
        if (sellerId is null) return Forbid();
        if (!ModelState.IsValid) return BadRequest("Check the bundle quantity and price, then review it again.");
        await using var transaction = await Commerce.Lock(db);
        var pair = await db.SellerProductComplements.SingleOrDefaultAsync(c => c.ComplementId == form.ComplementId
            && c.SellerId == sellerId && c.IsActive, cancellationToken);
        var location = await db.SellerLocations.SingleOrDefaultAsync(l => l.LocationId == form.LocationId
            && l.SellerId == sellerId && l.IsActive, cancellationToken);
        if (pair is null || location is null) return NotFound();
        var products = await db.Products.Where(p => p.SellerId == sellerId && p.Status != "archived"
            && (p.ProductId == pair.ProductId || p.ProductId == pair.ComplementProductId))
            .Include(p => p.Inventory).ToListAsync(cancellationToken);
        if (products.Count != 2) return NotFound();
        var primaryStock = await db.ProductLocationInventories.SingleOrDefaultAsync(i => i.ProductId == pair.ProductId
            && i.LocationId == form.LocationId, cancellationToken);
        var companionStock = await db.ProductLocationInventories.SingleOrDefaultAsync(i => i.ProductId == pair.ComplementProductId
            && i.LocationId == form.LocationId, cancellationToken);
        var mainUnits = checked(form.Quantity * pair.ProductUnitsPerBundle);
        var companionUnits = checked(form.Quantity * pair.ComplementUnitsPerBundle);
        if (primaryStock is null || companionStock is null
            || primaryStock.AvailableQuantity - primaryStock.ReservedQuantity < mainUnits
            || companionStock.AvailableQuantity - companionStock.ReservedQuantity < companionUnits)
            return Conflict("Stock changed since review. No bundle was reserved; return to recommendations and review again.");
        var product = products.Single(p => p.ProductId == pair.ProductId);
        var companion = products.Single(p => p.ProductId == pair.ComplementProductId);
        product.Inventory ??= new Inventory { ProductId = product.ProductId, LastUpdated = DateTime.UtcNow };
        companion.Inventory ??= new Inventory { ProductId = companion.ProductId, LastUpdated = DateTime.UtcNow };
        primaryStock.ReservedQuantity = checked(primaryStock.ReservedQuantity + mainUnits);
        companionStock.ReservedQuantity = checked(companionStock.ReservedQuantity + companionUnits);
        primaryStock.LastUpdated = companionStock.LastUpdated = DateTime.UtcNow;
        product.Inventory.ReservedQuantity = checked(product.Inventory.ReservedQuantity + mainUnits);
        companion.Inventory.ReservedQuantity = checked(companion.Inventory.ReservedQuantity + companionUnits);
        var draft = new SellerBundleDraft { SellerId = sellerId.Value, ProductId = pair.ProductId,
            ComplementProductId = pair.ComplementProductId, LocationId = form.LocationId, Quantity = form.Quantity,
            ProductUnitsPerBundle = pair.ProductUnitsPerBundle, ComplementUnitsPerBundle = pair.ComplementUnitsPerBundle,
            BundlePrice = decimal.Round(form.BundlePrice, 2), ConfirmedReason = pair.ConfirmedReason,
            Status = "draft", CreatedAt = DateTime.UtcNow };
        db.SellerBundleDrafts.Add(draft);
        db.InventoryMovements.AddRange(
            new InventoryMovement { Inventory = product.Inventory, LocationId = form.LocationId, MovementType = "bundle_reservation", QuantityChange = 0, Reason = $"Reserved {mainUnits} units for bundle draft.", CreatedAt = DateTime.UtcNow },
            new InventoryMovement { Inventory = companion.Inventory, LocationId = form.LocationId, MovementType = "bundle_reservation", QuantityChange = 0, Reason = $"Reserved {companionUnits} units for bundle draft.", CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return RedirectToAction(nameof(Center), new { productId = pair.ProductId, locationId = form.LocationId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelBundle(long id, CancellationToken cancellationToken)
    {
        var sellerId = await ApprovedSellerId(cancellationToken);
        if (sellerId is null) return Forbid();
        await using var transaction = await Commerce.Lock(db);
        var draft = await db.SellerBundleDrafts.SingleOrDefaultAsync(d => d.BundleDraftId == id
            && d.SellerId == sellerId && d.Status == "draft", cancellationToken);
        if (draft is null) return NotFound();
        var inventories = await db.Inventories.Where(i => i.ProductId == draft.ProductId || i.ProductId == draft.ComplementProductId)
            .ToDictionaryAsync(i => i.ProductId, cancellationToken);
        var rows = await db.ProductLocationInventories.Where(i => i.LocationId == draft.LocationId
            && (i.ProductId == draft.ProductId || i.ProductId == draft.ComplementProductId))
            .ToDictionaryAsync(i => i.ProductId, cancellationToken);
        var mainUnits = checked(draft.Quantity * draft.ProductUnitsPerBundle);
        var companionUnits = checked(draft.Quantity * draft.ComplementUnitsPerBundle);
        if (!rows.TryGetValue(draft.ProductId, out var mainRow) || !rows.TryGetValue(draft.ComplementProductId, out var companionRow)
            || !inventories.TryGetValue(draft.ProductId, out var mainInventory) || !inventories.TryGetValue(draft.ComplementProductId, out var companionInventory)
            || mainRow.ReservedQuantity < mainUnits || companionRow.ReservedQuantity < companionUnits
            || mainInventory.ReservedQuantity < mainUnits || companionInventory.ReservedQuantity < companionUnits)
            return Conflict("Could not safely release this reservation because the stock ledger does not match. Contact support before adjusting it.");
        mainRow.ReservedQuantity -= mainUnits; companionRow.ReservedQuantity -= companionUnits;
        mainInventory.ReservedQuantity -= mainUnits; companionInventory.ReservedQuantity -= companionUnits;
        mainRow.LastUpdated = companionRow.LastUpdated = DateTime.UtcNow;
        draft.Status = "cancelled";
        db.InventoryMovements.AddRange(
            new InventoryMovement { Inventory = mainInventory, LocationId = draft.LocationId, MovementType = "bundle_release", QuantityChange = 0, Reason = $"Released {mainUnits} units from cancelled bundle draft.", CreatedAt = DateTime.UtcNow },
            new InventoryMovement { Inventory = companionInventory, LocationId = draft.LocationId, MovementType = "bundle_release", QuantityChange = 0, Reason = $"Released {companionUnits} units from cancelled bundle draft.", CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return RedirectToAction(nameof(Center), new { productId = draft.ProductId, locationId = draft.LocationId });
    }

    [HttpGet]
    public async Task<IActionResult> ReviewBulkListing(long productId, long locationId, int quantity,
        CancellationToken cancellationToken)
    {
        var sellerId = await ApprovedSellerId(cancellationToken);
        if (sellerId is null) return RedirectToAction("Index", "Seller", new { notice = "seller-approval-required" });
        var product = await db.Products.AsNoTracking().Include(p => p.Inventory).Include(p => p.Listings)
            .SingleOrDefaultAsync(p => p.ProductId == productId && p.SellerId == sellerId
                && p.Status != "archived", cancellationToken);
        var location = await db.SellerLocations.AsNoTracking().SingleOrDefaultAsync(l => l.LocationId == locationId
            && l.SellerId == sellerId && l.IsActive, cancellationToken);
        if (product is null || location is null) return NotFound();
        var stock = await db.ProductLocationInventories.AsNoTracking().SingleOrDefaultAsync(i => i.ProductId == productId
            && i.LocationId == locationId, cancellationToken);
        var latest = product.Listings.MaxBy(l => l.ListingId);
        var unitPrice = latest is null ? null : latest.SellingMethod == "whole_lot"
            ? latest.LotPrice / Math.Max(1, latest.LotUnits ?? 1) : latest.UnitPrice;
        return View(new BulkListingReviewPage(product.ProductName, location.Name, stock?.AvailableQuantity ?? 0,
            stock?.ReservedQuantity ?? 0, Math.Max(1, quantity), unitPrice,
            new BulkListingReviewForm { ProductId = productId, LocationId = locationId,
                Quantity = Math.Max(1, quantity), LotPrice = Math.Max(0.01m, (unitPrice ?? 0.01m) * Math.Max(1, quantity)) }));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmBulkListing([Bind(Prefix = "Form")] BulkListingReviewForm form, CancellationToken cancellationToken)
    {
        var sellerId = await ApprovedSellerId(cancellationToken);
        if (sellerId is null) return Forbid();
        if (!ModelState.IsValid) return BadRequest("Check the lot quantity and total price.");
        await using var transaction = await Commerce.Lock(db);
        var product = await db.Products.Include(p => p.Inventory).SingleOrDefaultAsync(p => p.ProductId == form.ProductId
            && p.SellerId == sellerId && p.Status != "archived", cancellationToken);
        var location = await db.SellerLocations.SingleOrDefaultAsync(l => l.LocationId == form.LocationId
            && l.SellerId == sellerId && l.IsActive, cancellationToken);
        if (product is null || location is null) return NotFound();
        var stock = await db.ProductLocationInventories.SingleOrDefaultAsync(i => i.ProductId == form.ProductId
            && i.LocationId == form.LocationId, cancellationToken);
        if (stock is null || stock.AvailableQuantity - stock.ReservedQuantity < form.Quantity)
            return Conflict("Available stock changed since review. No listing draft was saved.");
        var inventory = product!.Inventory ??= new Inventory { ProductId = product.ProductId, LastUpdated = DateTime.UtcNow };
        db.Listings.Add(new Listing { ProductId = form.ProductId, FulfillmentLocationId = form.LocationId,
            SellingMethod = "whole_lot", UnitPrice = null, LotPrice = decimal.Round(form.LotPrice, 2),
            LotUnits = form.Quantity, MinOrderQuantity = 1, ListingQuantity = form.Quantity,
            Status = "draft", PublishedAt = null, ExpiresAt = null });
        db.InventoryMovements.Add(new InventoryMovement
        {
            Inventory = inventory, LocationId = form.LocationId,
            MovementType = "bulk_listing_draft", QuantityChange = 0,
            Reason = $"Created an unpublished whole-lot draft for {form.Quantity} units at {decimal.Round(form.LotPrice, 2):N2} JOD total.",
            CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return RedirectToAction("Listings", "Seller", new { notice = "bulk-draft-created" });
    }

    private async Task<long?> ApprovedSellerId(CancellationToken cancellationToken) => await db.SellerProfiles.AsNoTracking()
        .Where(s => s.UserId == UserId && s.VerificationStatus == "approved")
        .Select(s => (long?)s.SellerId).SingleOrDefaultAsync(cancellationToken);

    public async Task<IActionResult> Index(long? productId)
    {
        if (!await IsApprovedSeller()) return RedirectToAction("Index", "Seller", new { notice = "seller-approval-required" });
        var seller = await SellerSubscriptions.SellerId(db, UserId);
        if (!await SellerSubscriptions.CanUseAi(db, seller, environment.IsDevelopment())) return ChoosePlan(productId);
        var form = new SurplusForm();
        if (productId is long id)
        {
            var product = await Products.Include(p => p.Inventory).Include(p => p.Listings).SingleOrDefaultAsync(p => p.ProductId == id);
            if (product is null) return NotFound();
            var listing = product.Listings.MaxBy(l => l.ListingId);
            var since = DateTime.UtcNow.AddDays(-30);
            form = new SurplusForm
            {
                Name = product.ProductName, CategoryId = product.CategoryId, Quantity = product.Inventory?.AvailableQuantity ?? 0,
                Price = listing is null ? 0 : Commerce.Price(listing) / Commerce.UnitsPerPurchase(listing),
                AgeDays = Math.Clamp((DateTime.UtcNow - (listing?.PublishedAt ?? product.CreatedAt)).Days, 0, 3650),
                RecentSales = await db.OrderItems.Where(i => i.Listing.ProductId == id && i.Order.CreatedAt >= since
                    && i.Order.OrderStatus == "delivered").SumAsync(i => (int?)i.Quantity * (i.UnitsPerLot ?? 1)) ?? 0
            };
        }
        return await Show(form, productId);
    }

    [HttpPost, RequestSizeLimit(1_700_000)]
    public async Task<IActionResult> Index(SurplusForm form, long? productId, CancellationToken cancellationToken)
    {
        if (!await IsApprovedSeller(cancellationToken)) return RedirectToAction("Index", "Seller", new { notice = "seller-approval-required" });
        var seller = await SellerSubscriptions.SellerId(db, UserId, cancellationToken);
        if (!await SellerSubscriptions.CanUseAi(db, seller, environment.IsDevelopment(), cancellationToken)) return ChoosePlan(productId);
        Product? selectedProduct = null;
        if (productId.HasValue)
        {
            selectedProduct = await Products.Include(p => p.Inventory).Include(p => p.Listings)
                .SingleOrDefaultAsync(p => p.ProductId == productId.Value, cancellationToken);
            if (selectedProduct is null) return NotFound();
            var listing = selectedProduct.Listings.MaxBy(l => l.ListingId);
            var since = DateTime.UtcNow.AddDays(-30);
            form.Name = selectedProduct.ProductName;
            form.CategoryId = selectedProduct.CategoryId;
            form.Quantity = selectedProduct.Inventory?.AvailableQuantity ?? 0;
            if (listing is not null && Commerce.Price(listing) > 0)
                form.Price = Commerce.Price(listing) / Commerce.UnitsPerPurchase(listing);
            form.AgeDays = Math.Clamp((DateTime.UtcNow - (listing?.PublishedAt ?? selectedProduct.CreatedAt)).Days, 0, 3650);
            form.Condition = selectedProduct.ProductCondition is "Good" or "Fair" ? selectedProduct.ProductCondition : "New";
            form.RecentSales = await db.OrderItems.Where(i => i.Listing.ProductId == selectedProduct.ProductId
                    && i.Order.CreatedAt >= since && i.Order.OrderStatus == "delivered")
                .SumAsync(i => (int?)(i.Quantity * (i.UnitsPerLot ?? 1)), cancellationToken) ?? 0;
            foreach (var key in new[] { nameof(form.Name), nameof(form.CategoryId), nameof(form.Quantity),
                         nameof(form.AgeDays), nameof(form.Condition), nameof(form.RecentSales) })
                ModelState.Remove(key);
        }
        if (!await db.Categories.AnyAsync(c => c.IsActive && c.CategoryId == form.CategoryId, cancellationToken))
            ModelState.AddModelError(nameof(form.CategoryId), "Choose an active category.");
        var (photo, type) = await SellerAnalysisPhoto.ReadAsync(form.Photo, cancellationToken);
        if (form.Photo is not null && type is null)
            ModelState.AddModelError(nameof(form.Photo), "Choose a JPG, PNG or WEBP image up to 1.5 MB.");
        if (!ModelState.IsValid) return await Show(form, productId);

        var store = await aiContext.LoadAsync(seller, form.CategoryId, cancellationToken);
        SurplusAiResult recommendation;
        try
        {
            recommendation = await ai.AnalyzeSurplusAsync(store, new SurplusAiRequest(
                form.Name.Trim(), form.Quantity, form.Price > 0 ? form.Price : null, form.RecentSales,
                form.HorizonDays, form.AgeDays, form.Condition, selectedProduct is not null), cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            ModelState.AddModelError("", $"Local AI analysis failed. No free trial was used. {ex.Message}");
            return await Show(form, productId);
        }
        catch (HttpRequestException)
        {
            ModelState.AddModelError("", "Could not connect to local Ollama. Start Ollama and retry. No free trial was used.");
            return await Show(form, productId);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            ModelState.AddModelError("", "Local Ollama took too long to respond. No free trial was used; please retry.");
            return await Show(form, productId);
        }

        var (low, midpoint, high) = NormalizeForecast(recommendation, form.RecentSales, form.HorizonDays);
        var risk = form.RecentSales is null ? "Insufficient data" : (recommendation.Risk ?? "").Trim() switch
        {
            "High" => "High", "Moderate" => "Moderate", "Low" => "Low", _ => "Moderate"
        };
        var action = Limit(recommendation.Recommendation, 240);
        if (string.IsNullOrWhiteSpace(action)) action = "Review the product's price and recent sales";
        var forecast = new SurplusForecast(form.RecentSales, form.HorizonDays, midpoint, low, high, risk,
            Limit(recommendation.Reasoning, 1200), Math.Clamp(recommendation.Confidence, 0, 100), ai.Model,
            Limit(recommendation.PricingGuidance, 500), selectedProduct is not null);
        var row = new RecommendationAnalysis
        {
            SellerId = seller, InventoryProductId = selectedProduct?.ProductId, ProductName = form.Name.Trim(),
            QuantityOnHand = form.Quantity, SalesPerWeek = form.RecentSales * 7m / 30m,
            SuggestedAction = action, Photo = photo, PhotoType = type, ForecastJson = JsonSerializer.Serialize(forecast),
            AnalysisJson = JsonSerializer.Serialize(new { form.CategoryId, form.Price, form.Condition, form.AgeDays,
                SalesAreFromOrderHistory = selectedProduct is not null })
        };
        await using var transaction = await Commerce.Lock(db);
        if (!await SellerSubscriptions.ConsumeAiTrial(db, seller, environment.IsDevelopment(), cancellationToken))
            return ChoosePlan(productId);
        db.RecommendationAnalyses.Add(row);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return RedirectToAction(nameof(Report), new { id = row.RecommendationId });
    }

    private Task<bool> IsApprovedSeller(CancellationToken cancellationToken = default) => db.SellerProfiles.AsNoTracking()
        .AnyAsync(s => s.UserId == UserId && s.VerificationStatus == "approved", cancellationToken);

    public async Task<IActionResult> Report(long id)
    {
        var analysis = await Mine.SingleOrDefaultAsync(r => r.RecommendationId == id);
        if (analysis is null) return NotFound();
        ViewBag.Forecast = SurplusForecast.Read(analysis.ForecastJson);
        return View(analysis);
    }

    public async Task<IActionResult> Photo(long id)
    {
        var image = await Mine.Where(r => r.RecommendationId == id).Select(r => new { r.Photo, r.PhotoType }).SingleOrDefaultAsync();
        if (image?.Photo is null || image.PhotoType is null) return NotFound();
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers.CacheControl = "private, no-store";
        return File(image.Photo, image.PhotoType);
    }

    private IActionResult ChoosePlan(long? productId) => RedirectToAction("Plans", "Seller", new { productId, required = true });

    private async Task<IActionResult> Show(SurplusForm form, long? productId)
    {
        ViewBag.ProductId = productId;
        var seller = await SellerSubscriptions.SellerId(db, UserId);
        ViewBag.FreeTrialsRemaining = await SellerSubscriptions.FreeTrialsRemaining(db, seller);
        ViewBag.PremiumActive = await SellerSubscriptions.HasPremium(db, seller, DateTime.UtcNow, environment.IsDevelopment());
        ViewBag.Categories = await db.Categories.AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.CategoryName).ToListAsync();
        ViewBag.Listings = await Products.OrderBy(p => p.ProductName).Select(p => new SellerAnalysisSummary(p.ProductId, p.ProductName, null)).ToListAsync();
        ViewBag.History = await Mine.OrderByDescending(r => r.RecommendationId)
            .Select(r => new SellerAnalysisSummary(r.RecommendationId, r.ProductName, r.SuggestedAction)).Take(20).ToListAsync();
        return View("Index", form);
    }

    private static (int? Low, int? Midpoint, int? High) NormalizeForecast(
        SurplusAiResult result, int? recentSales, int horizonDays)
    {
        if (recentSales is null || result.ForecastLow is null || result.ForecastMidpoint is null || result.ForecastHigh is null)
            return (null, null, null);
        var ceiling = (int)Math.Clamp(Math.Ceiling(recentSales.Value * (horizonDays / 30d) * 5d), 0, 1_000_000);
        var ordered = new[] { result.ForecastLow.Value, result.ForecastMidpoint.Value, result.ForecastHigh.Value }
            .Select(value => Math.Clamp(value, 0, ceiling)).OrderBy(value => value).ToArray();
        return (ordered[0], ordered[1], ordered[2]);
    }

    private static string Limit(string? value, int maximum) => string.IsNullOrWhiteSpace(value)
        ? "" : value.Trim()[..Math.Min(value.Trim().Length, maximum)];
}
