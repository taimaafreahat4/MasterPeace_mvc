using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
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
    private sealed record CatalogStock(long ProductId, long LocationId, string Name, bool IsActive,
        int AvailableQuantity, int ReservedQuantity, int IncomingQuantity);
    private sealed record CatalogBundleScan(int Scanned, IReadOnlyList<CatalogPairFromAi> Pairs,
        DateTime? ScannedAt = null, string? Message = null);
    private IQueryable<RecommendationAnalysis> Mine => db.RecommendationAnalyses.AsNoTracking().Where(r => r.Seller.UserId == UserId);
    private IQueryable<Product> Products => db.Products.AsNoTracking().Where(p => p.Seller.UserId == UserId
        && p.Status != "archived" && (p.Sku == null || !p.Sku.StartsWith(SellerBundleStock.SkuPrefix)));

    [HttpGet]
    public Task<IActionResult> Center(long? productId, long? locationId, CancellationToken cancellationToken)
        => ShowCenterAsync(productId, locationId, false, cancellationToken);

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> AnalyzeCatalogBundles(long? productId, long? locationId, CancellationToken cancellationToken)
        => ShowCenterAsync(productId, locationId, true, cancellationToken);

    private async Task<IActionResult> ShowCenterAsync(long? productId, long? locationId, bool analyzeCatalog,
        CancellationToken cancellationToken)
    {
        if (!await IsApprovedSeller(cancellationToken)) return RedirectToAction("Index", "Seller", new { notice = "seller-approval-required" });
        var sellerId = await SellerSubscriptions.SellerId(db, UserId, cancellationToken);
        var products = await db.Products.AsNoTracking().Where(p => p.SellerId == sellerId && p.Status != "archived"
                && (p.Sku == null || !p.Sku.StartsWith(SellerBundleStock.SkuPrefix)))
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
                Reserved = p.Inventory == null ? 0 : p.Inventory.ReservedQuantity,
                UnitCost = p.Inventory == null ? null : p.Inventory.UnitCost }).ToListAsync(cancellationToken);
        var stockRows = await db.ProductLocationInventories.AsNoTracking()
            .Where(i => productIds.Contains(i.ProductId) && i.Location.SellerId == sellerId)
            .Select(i => new CatalogStock(i.ProductId, i.LocationId, i.Location.Name, i.Location.IsActive,
                i.AvailableQuantity, i.ReservedQuantity, i.IncomingQuantity)).ToListAsync(cancellationToken);
        var now = DateTime.UtcNow;
        var cutoff = now.AddDays(-30);
        var saleRows = new List<SalesSlice>();
        var includesSimulatedSales = false;
        if (productIds.Length > 0)
        {
            var candidates = await db.OrderItems.AsNoTracking()
            .Where(i => i.SellerId == sellerId && i.Order.OrderStatus == "delivered"
                && (i.Order.CreatedAt >= cutoff || i.Order.Shipments.Any(s => s.SellerId == sellerId && s.DeliveredAt >= cutoff))
                && productIds.Contains(i.Listing.ProductId))
            .Select(i => new { i.Listing.ProductId, i.FulfilledLocationId, Units = (long)i.Quantity * (i.UnitsPerLot ?? 1),
                Test = i.Order.GuestEmail == RecommendationDemo.SimulatedSalesEmail || i.Order.Shipments.Any(s =>
                    s.ShipmentEvents.Any(e => e.EventDescription == TestDelivery.Completed)),
                DeliveredAt = i.Order.Shipments.Where(s => s.SellerId == sellerId).Select(s => s.DeliveredAt).FirstOrDefault() ?? i.Order.CreatedAt })
                .ToListAsync(cancellationToken);
            includesSimulatedSales = candidates.Any(s => s.Test && s.DeliveredAt >= cutoff && s.DeliveredAt <= now);
            saleRows.AddRange(candidates.Where(s => !s.Test && s.DeliveredAt >= cutoff && s.DeliveredAt <= now)
                .Select(s => new SalesSlice(s.ProductId, s.FulfilledLocationId, s.Units)));
        }
        var directSales = saleRows.ToLookup(s => (s.ProductId, s.FulfilledLocationId));
        if (productIds.Length > 0 && sellerId is long activeSeller)
        {
            var components = await SellerBundleStock.DeliveredComponents(db, activeSeller)
                .Where(m => productIds.Contains(m.Inventory.ProductId) && (m.ReferenceOrder!.CreatedAt >= cutoff
                    || m.ReferenceOrder.Shipments.Any(s => s.SellerId == activeSeller && s.DeliveredAt >= cutoff)))
                .Select(m => new { m.Inventory.ProductId, m.LocationId, Units = -(long)m.QuantityChange,
                    Test = m.ReferenceOrder!.GuestEmail == RecommendationDemo.SimulatedSalesEmail || m.ReferenceOrder.Shipments.Any(s =>
                        s.ShipmentEvents.Any(e => e.EventDescription == TestDelivery.Completed)),
                    DeliveredAt = m.ReferenceOrder!.Shipments.Where(s => s.SellerId == activeSeller)
                        .Select(s => s.DeliveredAt).FirstOrDefault() ?? m.ReferenceOrder.CreatedAt })
                .ToListAsync(cancellationToken);
            includesSimulatedSales |= components.Any(s => s.Test && s.DeliveredAt >= cutoff && s.DeliveredAt <= now);
            saleRows.AddRange(components.Where(s => !s.Test && s.DeliveredAt >= cutoff && s.DeliveredAt <= now)
                .Select(s => new SalesSlice(s.ProductId, s.LocationId, s.Units)));
        }
        var stockByProduct = stockRows.ToLookup(s => s.ProductId);
        var inventoryByProduct = inventories.ToDictionary(i => i.ProductId);
        var salesByProduct = saleRows.ToLookup(s => s.ProductId);
        var summaries = products.Select(p =>
        {
            var rows = stockByProduct[p.ProductId];
            var legacy = inventoryByProduct.GetValueOrDefault(p.ProductId);
            var available = !rows.Any() ? legacy?.Available ?? 0 : rows.Where(r => r.IsActive).Sum(r => r.AvailableQuantity);
            var reserved = !rows.Any() ? legacy?.Reserved ?? 0 : rows.Where(r => r.IsActive).Sum(r => r.ReservedQuantity);
            var incoming = rows.Where(r => r.IsActive).Sum(r => r.IncomingQuantity);
            var sales = salesByProduct[p.ProductId].Sum(s => Math.Max(0, s.Units));
            return new RecommendationInventoryItem(p.ProductId, p.Name, p.Sku, available, reserved, incoming,
                salesByProduct[p.ProductId].Any() ? (int)Math.Min(int.MaxValue, sales) : null,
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
            forecast = await forecasts.BuildAsync(sellerId, selectedProductId, sourceLocationId, 30,
                cancellationToken, excludeSimulatedSales: true);
            var source = forecast?.Locations.FirstOrDefault(l => l.LocationId == sourceLocationId);
            var sourceAvailable = sourceLocationId is null ? forecast?.Available ?? 0 : source?.Available ?? 0;
            var sourceReserved = sourceLocationId is null ? forecast?.Reserved ?? 0 : source?.Reserved ?? 0;
            var sourceFree = Math.Max(0, sourceAvailable - sourceReserved);
            var sourceSales = source?.SalesLast30Days;
            sourceReserve = forecast?.HasSalesEvidence == true && sourceSales is int recorded
                ? Math.Min(sourceFree, (int)Math.Ceiling(recorded * 1.2d)) : sourceFree;

            if (sourceLocationId is long sourceId && source is not null && forecast?.HasSalesEvidence == true)
            {
                var sourceUnits = directSales[(selectedProductId, sourceId)].Sum(s => s.Units);
                foreach (var target in forecast.Locations.Where(l => l.LocationId is long targetId && targetId != sourceId))
                {
                    var targetSales = directSales[(selectedProductId, target.LocationId)].Sum(s => s.Units);
                    var targetFree = Math.Max(0, target.Available - target.Reserved);
                    var proposed = Math.Min(sourceFree - sourceReserve,
                        SafeTransferLimit(sourceFree, sourceUnits, targetFree, target.Incoming, targetSales));
                    if (proposed <= 0) continue;
                    transferQuantity = proposed;
                    transferTargetId = target.LocationId;
                    transferReason = $"{source.LocationName} has {sourceUnits:N0} delivered sales and {sourceFree:N0} free units; {target.LocationName} has {targetFree:N0} free units against {targetSales:N0} delivered sales in the last 30 days.";
                    break;
                }
            }

            var pairings = await db.SellerProductComplements.AsNoTracking()
                .Where(c => c.SellerId == sellerId && c.ProductId == selectedProductId && c.IsActive
                    && c.ComplementProduct.SellerId == sellerId && c.ComplementProduct.Status != "archived"
                    && c.ComplementProduct.ApprovalStatus != "rejected")
                .Include(c => c.ComplementProduct).OrderBy(c => c.ComplementId).ToListAsync(cancellationToken);
            var selectedProduct = products.Single(p => p.ProductId == selectedProductId);
            if (SellerBundleStock.IsDress(selectedProduct.Name) && sourceLocationId is long pairingLocation)
            {
                var candidates = products.Where(p => SellerBundleStock.IsSunglasses(p.Name)
                    && pairings.All(pair => pair.ComplementProductId != p.ProductId)
                    && stockRows.Any(row => row.ProductId == p.ProductId && row.LocationId == pairingLocation
                        && row.IsActive && row.AvailableQuantity > row.ReservedQuantity))
                    .Select(p => p.ProductId).ToArray();
                var companions = await db.Products.AsNoTracking().Where(p => candidates.Contains(p.ProductId)
                    && p.ApprovalStatus != "rejected").OrderBy(p => p.ProductId).Take(3).ToListAsync(cancellationToken);
                pairings.AddRange(companions.Select(companion => new SellerProductComplement
                {
                    ComplementProductId = companion.ProductId, ComplementProduct = companion,
                    ProductUnitsPerBundle = 1, ComplementUnitsPerBundle = 1, ConfirmedReason = SellerBundleStock.OutfitReason
                }));
            }
            var freeForBundleProduct = Math.Max(0, sourceFree - transferQuantity - sourceReserve);
            var chosenBundleAllocation = 0;
            foreach (var pair in pairings)
            {
                var companion = stockRows.FirstOrDefault(r => r.ProductId == pair.ComplementProductId && r.LocationId == sourceLocationId && r.IsActive);
                var companionFree = companion is null ? 0 : Math.Max(0, companion.AvailableQuantity - companion.ReservedQuantity);
                var pilotStock = forecast?.HasSalesEvidence == true ? freeForBundleProduct
                    : Math.Min(3, Math.Max(0, sourceFree - transferQuantity));
                var mainCapacity = pilotStock / pair.ProductUnitsPerBundle;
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
            sourceReserve = Math.Min(sourceReserve, Math.Max(0, sourceFree - transferQuantity - chosenBundleAllocation));
        }

        var drafts = await db.SellerBundleDrafts.AsNoTracking()
            .Where(d => d.SellerId == sellerId && (d.Status == "draft" || d.Status == "submitted"))
            .Include(d => d.Product).Include(d => d.ComplementProduct).Include(d => d.Location)
            .OrderByDescending(d => d.CreatedAt)
            .Select(d => new SellerBundleDraftOption(d.BundleDraftId, d.Product.ProductName,
                d.ComplementProduct.ProductName, d.Location.Name, d.Quantity, d.BundlePrice,
                d.ProductUnitsPerBundle, d.ComplementUnitsPerBundle, d.Status))
            .ToListAsync(cancellationToken);
        var catalog = await BuildCatalogBundlesAsync(sellerId, summaries, stockRows, saleRows, analyzeCatalog, cancellationToken);
        var unitCosts = inventories.ToDictionary(i => i.ProductId, i => i.UnitCost);
        var bundleProductIds = catalog.Suggestions.SelectMany(bundle => new[] { bundle.ProductId, bundle.CompanionId })
            .Distinct().ToArray();
        var bundlePrices = await LoadBundleUnitPricesAsync(sellerId, bundleProductIds, cancellationToken);
        var bundles = catalog.Suggestions.Select(bundle => bundle with
        {
            Pricing = BundlePricing.Calculate(bundlePrices.GetValueOrDefault(bundle.ProductId), bundle.ProductUnitsPerBundle,
                unitCosts.GetValueOrDefault(bundle.ProductId), bundlePrices.GetValueOrDefault(bundle.CompanionId),
                bundle.CompanionUnitsPerBundle, unitCosts.GetValueOrDefault(bundle.CompanionId))
        }).ToList();
        var stockIdeas = BuildStockIdeas(products, locations, stockByProduct, directSales,
            saleRows.ToLookup(s => (s.ProductId, s.FulfilledLocationId)));
        var impact = MeasureImpact(bundles, stockIdeas, stockRows, unitCosts);
        var activity = await LoadRecommendationActivityAsync(sellerId, drafts, cancellationToken);
        var picturedIds = bundleProductIds.Concat(stockIdeas.Select(idea => idea.ProductId)).Distinct().ToArray();
        var photoRows = picturedIds.Length == 0 ? [] : await Products.Where(product => picturedIds.Contains(product.ProductId))
            .Select(product => new { product.ProductId, Image = product.ProductImages.Where(image => image.IsPrimary)
                .Select(image => image.ImageUrl).FirstOrDefault() }).ToListAsync(cancellationToken);
        return View(nameof(Center), new RecommendationCenterPageModel(summaries, products, locations, bundleOptions, drafts,
            productId, sourceLocationId, forecast, sourceReserve, transferQuantity, transferTargetId,
            transferReason, bundleQuantity, bulkQuantity, locations.Count > 0)
        {
            CatalogBundles = bundles,
            CatalogProductsScanned = catalog.Scanned,
            CatalogBundleMessage = catalog.Message,
            CatalogScannedAt = catalog.ScannedAt,
            IncludesSimulatedSales = includesSimulatedSales,
            StockIdeas = stockIdeas,
            Impact = impact,
            Activity = activity,
            ProductPhotos = photoRows.ToDictionary(row => row.ProductId, row =>
                ProductPresentation.SavedImage(row.ProductId, row.Image)),
            HasDemoCatalog = products.Any(product => product.Sku?.StartsWith(RecommendationDemo.SkuPrefix, StringComparison.Ordinal) == true)
        });
    }

    private async Task<(IReadOnlyList<StoreBundleSuggestion> Suggestions, int Scanned, string? Message, DateTime? ScannedAt)> BuildCatalogBundlesAsync(
        long? sellerId, IReadOnlyList<RecommendationInventoryItem> summaries, IReadOnlyList<CatalogStock> stocks,
        IReadOnlyList<SalesSlice> sales, bool analyze, CancellationToken cancellationToken)
    {
        var totalFree = summaries.ToDictionary(p => p.ProductId, p => Math.Max(0, p.Available - p.Reserved));
        var delivered = sales.ToLookup(s => (s.ProductId, s.FulfilledLocationId));
        var eligibleStock = stocks.Where(s => s.IsActive && s.AvailableQuantity > s.ReservedQuantity
            && totalFree.GetValueOrDefault(s.ProductId) > 0).ToLookup(s => s.ProductId);
        var products = await Products.Where(p => p.ApprovalStatus != "rejected" && p.Listings.Any(l => l.Status != "archived"))
            .Select(p => new { p.ProductId, p.ProductName, Category = p.Category.CategoryName, p.Description })
            .OrderBy(p => p.Category).ThenBy(p => p.ProductId).ToListAsync(cancellationToken);
        var candidates = products
            .Select(p => new CatalogProductForAi(p.ProductId, Limit(p.ProductName, 100), p.Category,
                string.IsNullOrWhiteSpace(p.Description) ? null : Limit(p.Description, 160),
                eligibleStock[p.ProductId].Select(stock => new CatalogBundleAvailability(stock.LocationId,
                    Math.Min(totalFree[p.ProductId], stock.AvailableQuantity - stock.ReservedQuantity),
                    (int)Math.Min(int.MaxValue, delivered[(p.ProductId, stock.LocationId)].Sum(s => s.Units))))
                .ToList()))
            .Where(p => p.Locations.Count > 0).ToList();
        var sharedLocations = candidates.SelectMany(p => p.Locations).GroupBy(l => l.LocationId)
            .Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        var eligible = candidates.Select(p => p with { Locations = p.Locations.Where(l => sharedLocations.Contains(l.LocationId)).ToList() })
            .Where(p => p.Locations.Count > 0).ToList();
        if (eligible.Count < 2)
        {
            var reason = "A bundle needs two listed products with free stock at the same location.";
            var key = $"seller-catalog-bundles-{UserId}";
            if (analyze)
            {
                var checkedAt = DateTime.UtcNow;
                HttpContext.Session.SetString(key, JsonSerializer.Serialize(new CatalogBundleScan(0, [], checkedAt, reason)));
                return ([], 0, reason, checkedAt);
            }
            var savedScan = HttpContext.Session.GetString(key);
            var lastCheckedAt = savedScan is null ? null : JsonSerializer.Deserialize<CatalogBundleScan>(savedScan)?.ScannedAt;
            return ([], 0, lastCheckedAt.HasValue ? reason : null, lastCheckedAt);
        }

        var byId = eligible.ToDictionary(p => p.Id);
        var confirmed = await db.SellerProductComplements.AsNoTracking()
            .Where(pair => pair.SellerId == sellerId && pair.IsActive).OrderBy(pair => pair.ComplementId)
            .ToListAsync(cancellationToken);
        var results = new List<StoreBundleSuggestion>();
        var seen = new HashSet<(long, long)>();

        static bool MentionsProduct(string reason, CatalogProductForAi product) =>
            product.Name.Split([' ', '-', '/'], StringSplitOptions.RemoveEmptyEntries)
                .Any(word => word.Length >= 4 && reason.Contains(word, StringComparison.OrdinalIgnoreCase));

        bool IsSpecificReason(CatalogPairFromAi proposal) =>
            !string.IsNullOrWhiteSpace(proposal.Reason)
            && proposal.Reason.Trim().Length >= 50
            && byId.TryGetValue(proposal.ProductId, out var first)
            && byId.TryGetValue(proposal.CompanionId, out var second)
            && MentionsProduct(proposal.Reason, first)
            && MentionsProduct(proposal.Reason, second);

        void AddPair(long mainId, long companionId, string? reason, SellerProductComplement? pair = null)
        {
            if (mainId == companionId || string.IsNullOrWhiteSpace(reason)
                || !byId.TryGetValue(mainId, out var main) || !byId.TryGetValue(companionId, out var companion)) return;
            var key = (Math.Min(mainId, companionId), Math.Max(mainId, companionId));
            if (seen.Contains(key)) return;
            var option = main.Locations.Join(companion.Locations, l => l.LocationId, l => l.LocationId, (left, right) =>
                new { Main = left, Companion = right,
                    Quantity = Math.Min(12, Math.Min(BundlePilotCapacity(left, pair?.ProductUnitsPerBundle ?? 1),
                        BundlePilotCapacity(right, pair?.ComplementUnitsPerBundle ?? 1))) })
                .Where(l => l.Quantity > 0).OrderByDescending(l => l.Quantity).ThenBy(l => l.Main.LocationId).FirstOrDefault();
            if (option is null) return;
            seen.Add(key);
            results.Add(new StoreBundleSuggestion(mainId, main.Name, companionId, companion.Name,
                option.Main.LocationId, eligibleStock[mainId].First(l => l.LocationId == option.Main.LocationId).Name,
                option.Quantity, option.Main.Free, option.Companion.Free,
                option.Main.Delivered30Days, option.Companion.Delivered30Days, Limit(reason, 300), pair?.ComplementId)
            {
                ProductUnitsPerBundle = pair?.ProductUnitsPerBundle ?? 1,
                CompanionUnitsPerBundle = pair?.ComplementUnitsPerBundle ?? 1
            });
        }

        foreach (var pair in confirmed) AddPair(pair.ProductId, pair.ComplementProductId, pair.ConfirmedReason, pair);
        var sessionKey = $"seller-catalog-bundles-{UserId}";
        var scanned = 0;
        string? message = null;
        DateTime? scannedAt = analyze ? DateTime.UtcNow : null;
        if (analyze)
        {
            // Small cross-category samples help the local model connect complementary items across batches.
            var crossCategory = eligible.GroupBy(p => p.Category)
                .Select(g => g.MaxBy(p => p.Locations.Max(l => l.Free))!).Take(12).ToList();
            try
            {
                var explainedPairs = new HashSet<(long, long)>();
                foreach (var batch in eligible.Chunk(48))
                {
                    var input = batch.Concat(crossCategory).DistinctBy(p => p.Id).ToList();
                    var confirmedInBatch = confirmed.Where(pair => input.Any(p => p.Id == pair.ProductId)
                            && input.Any(p => p.Id == pair.ComplementProductId))
                        .Select(pair => (pair.ProductId, CompanionId: pair.ComplementProductId)).Take(8).ToList();
                    var proposed = await ai.SuggestCatalogPairsAsync(input, confirmedInBatch, cancellationToken);
                    scanned += batch.Length;
                    var suppliedIds = input.Select(p => p.Id).ToHashSet();
                    foreach (var pair in proposed.Where(p => p is not null && suppliedIds.Contains(p.ProductId)
                        && suppliedIds.Contains(p.CompanionId) && IsSpecificReason(p)).Take(8))
                    {
                        var existingIndex = results.FindIndex(bundle =>
                            Math.Min(bundle.ProductId, bundle.CompanionId) == Math.Min(pair.ProductId, pair.CompanionId)
                            && Math.Max(bundle.ProductId, bundle.CompanionId) == Math.Max(pair.ProductId, pair.CompanionId));
                        if (existingIndex >= 0)
                            results[existingIndex] = results[existingIndex] with { Reason = Limit(pair.Reason!, 300) };
                        else
                            AddPair(pair.ProductId, pair.CompanionId, pair.Reason);
                        explainedPairs.Add((Math.Min(pair.ProductId, pair.CompanionId), Math.Max(pair.ProductId, pair.CompanionId)));
                    }
                }
                foreach (var pair in confirmed.Take(8))
                {
                    if (explainedPairs.Contains((Math.Min(pair.ProductId, pair.ComplementProductId),
                        Math.Max(pair.ProductId, pair.ComplementProductId)))) continue;
                    if (!byId.TryGetValue(pair.ProductId, out var first)
                        || !byId.TryGetValue(pair.ComplementProductId, out var second)) continue;
                    try
                    {
                        var reason = await ai.ExplainConfirmedPairAsync(first, second, cancellationToken);
                        var explanation = new CatalogPairFromAi(first.Id, second.Id, reason);
                        if (!IsSpecificReason(explanation)) continue;
                        var index = results.FindIndex(bundle => bundle.ConfirmedPairId == pair.ComplementId);
                        if (index >= 0) results[index] = results[index] with { Reason = Limit(reason!, 300) };
                    }
                    catch (Exception ex) when ((ex is HttpRequestException or InvalidOperationException or OperationCanceledException)
                        && !cancellationToken.IsCancellationRequested)
                    {
                        // Keep the seller's saved reason if the local model cannot improve it.
                    }
                }
                if (results.Count == 0)
                    message = $"The scan reviewed {scanned} products with stock at a shared location. No compatible pair had enough free stock for a trial bundle.";
            }
            catch (Exception ex) when ((ex is HttpRequestException or InvalidOperationException or OperationCanceledException)
                && !cancellationToken.IsCancellationRequested)
            {
                message = $"The local AI scan stopped after reviewing {scanned} of {eligible.Count} eligible products. Check Ollama and try again.";
            }
        }

        if (!analyze && HttpContext.Session.GetString(sessionKey) is { } saved)
        {
            var lastScan = JsonSerializer.Deserialize<CatalogBundleScan>(saved);
            if (lastScan is not null)
            {
                foreach (var pair in lastScan.Pairs)
                {
                    var existingIndex = results.FindIndex(bundle =>
                        Math.Min(bundle.ProductId, bundle.CompanionId) == Math.Min(pair.ProductId, pair.CompanionId)
                        && Math.Max(bundle.ProductId, bundle.CompanionId) == Math.Max(pair.ProductId, pair.CompanionId));
                    if (existingIndex >= 0 && IsSpecificReason(pair))
                        results[existingIndex] = results[existingIndex] with { Reason = Limit(pair.Reason!, 300) };
                    else if (existingIndex < 0 && IsSpecificReason(pair))
                        AddPair(pair.ProductId, pair.CompanionId, pair.Reason);
                }
                scanned = lastScan.Scanned;
                scannedAt = lastScan.ScannedAt;
                if (results.Count == 0 && lastScan.Scanned > 0) message = lastScan.Message;
            }
        }
        var visibleBundles = results.OrderByDescending(s => s.ProductDelivered == 0)
            .ThenByDescending(s => s.Quantity).ThenByDescending(s => s.ProductFree)
            .Take(12).ToList();
        if (analyze)
        {
            var savedPairs = visibleBundles
                .Select(bundle => new CatalogPairFromAi(bundle.ProductId, bundle.CompanionId, bundle.Reason)).ToList();
            HttpContext.Session.SetString(sessionKey, JsonSerializer.Serialize(new CatalogBundleScan(scanned, savedPairs, scannedAt, message)));
        }

        return (visibleBundles, scanned, message, scannedAt);
    }

    private static List<RecommendationStockIdea> BuildStockIdeas(IReadOnlyList<SellerProductOption> products,
        IReadOnlyList<SellerLocationOption> locations, ILookup<long, CatalogStock> stock,
        ILookup<(long, long?), SalesSlice> directSales, ILookup<(long, long?), SalesSlice> allSales)
    {
        var ideas = new List<RecommendationStockIdea>();
        foreach (var product in products)
        {
            var stockAtLocation = stock[product.ProductId].Where(row => row.IsActive).ToDictionary(row => row.LocationId);
            var branches = locations.Select(location =>
            {
                var row = stockAtLocation.GetValueOrDefault(location.LocationId);
                var key = (product.ProductId, (long?)location.LocationId);
                return (Location: location, Free: row is null ? 0 : Math.Max(0, row.AvailableQuantity - row.ReservedQuantity),
                    Incoming: row?.IncomingQuantity ?? 0, Direct: directSales[key].Sum(s => s.Units),
                    Sold: (int)Math.Min(int.MaxValue, allSales[key].Sum(s => Math.Max(0, s.Units))));
            }).ToList();

            // Show the strongest transfer and lot per product so competing routes stay reviewable.
            RecommendationStockIdea? bestTransfer = null;
            foreach (var source in branches.Where(branch => branch.Free > 0 && branch.Direct > 0))
            {
                foreach (var target in branches.Where(branch => branch.Location.LocationId != source.Location.LocationId && branch.Direct > 0))
                {
                    var quantity = SafeTransferLimit(source.Free, source.Direct, target.Free, target.Incoming, target.Direct);
                    if (quantity <= (bestTransfer?.Quantity ?? 0)) continue;
                    bestTransfer = new RecommendationStockIdea(product.ProductId, product.Name, source.Location.LocationId,
                        source.Location.Name, quantity, source.Free, (int)Math.Min(int.MaxValue, source.Direct),
                        SalesBuffer(source.Free, source.Direct), target.Location.LocationId, target.Location.Name, target.Free,
                        (int)Math.Min(int.MaxValue, target.Direct), target.Incoming);
                }
            }
            if (bestTransfer is not null) ideas.Add(bestTransfer);

            RecommendationStockIdea? bestLot = null;
            foreach (var branch in branches.Where(branch => branch.Free > 0 && branch.Sold > 0))
            {
                var keepForSales = SalesBuffer(branch.Free, branch.Sold);
                var transferUnits = bestTransfer?.LocationId == branch.Location.LocationId ? bestTransfer.Quantity : 0;
                var excess = Math.Clamp(branch.Free - keepForSales - transferUnits, 0, 1_000_000);
                if (excess < 10) continue;
                // Suggest a first lot rather than locking nearly all excess stock into one offer.
                var quantity = Math.Min(excess, Math.Clamp(branch.Sold * 2, 10, 100));
                if (quantity <= (bestLot?.Quantity ?? 0)) continue;
                bestLot = new RecommendationStockIdea(product.ProductId, product.Name, branch.Location.LocationId,
                    branch.Location.Name, quantity, branch.Free, branch.Sold, keepForSales);
            }
            if (bestLot is not null) ideas.Add(bestLot);
        }
        return ideas.OrderByDescending(i => i.Quantity).ThenBy(i => i.ProductName).ToList();
    }

    private static int SalesBuffer(int free, long delivered) =>
        (int)Math.Min(free, Math.Ceiling(delivered * 1.2d));

    private static int SafeTransferLimit(int sourceFree, long sourceSales, int targetFree, int targetIncoming, long targetSales)
    {
        if (sourceSales <= 0 || targetSales <= 0) return 0;
        var shortage = Math.Max(0, targetSales - targetFree - targetIncoming);
        return (int)Math.Min(20, Math.Min(sourceFree - SalesBuffer(sourceFree, sourceSales), shortage));
    }

    private static List<RecommendationImpact> MeasureImpact(IReadOnlyList<StoreBundleSuggestion> bundles,
        IReadOnlyList<RecommendationStockIdea> ideas, IReadOnlyList<CatalogStock> stock,
        IReadOnlyDictionary<long, decimal?> unitCosts)
    {
        var remaining = stock.Where(s => s.IsActive).ToDictionary(s => (s.ProductId, s.LocationId),
            s => Math.Max(0, s.AvailableQuantity - s.ReservedQuantity));
        var impact = new List<RecommendationImpact>();
        var current = new RecommendationImpact("Bundles", 0, 0, 0);

        void Count(long productId, long locationId, int quantity)
        {
            var key = (productId, locationId);
            var used = Math.Min(quantity, remaining.GetValueOrDefault(key));
            if (used <= 0) return;
            remaining[key] -= used;
            var unitCost = unitCosts.GetValueOrDefault(productId);
            current = current with { Units = current.Units + used };
            if (unitCost is >= 0)
                current = current with { PricedUnits = current.PricedUnits + used, Cost = current.Cost + used * unitCost.Value };
        }

        foreach (var bundle in bundles)
        {
            var count = Math.Min(bundle.Quantity, Math.Min(
                remaining.GetValueOrDefault((bundle.ProductId, bundle.LocationId)) / bundle.ProductUnitsPerBundle,
                remaining.GetValueOrDefault((bundle.CompanionId, bundle.LocationId)) / bundle.CompanionUnitsPerBundle));
            Count(bundle.ProductId, bundle.LocationId, count * bundle.ProductUnitsPerBundle);
            Count(bundle.CompanionId, bundle.LocationId, count * bundle.CompanionUnitsPerBundle);
        }
        impact.Add(current);
        foreach (var (type, isTransfer) in new[] { ("Transfers", true), ("Whole lots", false) })
        {
            current = new RecommendationImpact(type, 0, 0, 0);
            foreach (var idea in ideas.Where(idea => idea.TargetId.HasValue == isTransfer))
                Count(idea.ProductId, idea.LocationId, idea.Quantity);
            impact.Add(current);
        }
        return impact;
    }

    private async Task<List<RecommendationActivity>> LoadRecommendationActivityAsync(long? sellerId,
        IReadOnlyList<SellerBundleDraftOption> drafts, CancellationToken cancellationToken)
    {
        var bundleSkus = drafts.Where(d => d.Status == "submitted").Select(d => SellerBundleStock.Sku(d.BundleDraftId)).ToArray();
        var approvals = await db.Products.AsNoTracking().Where(p => p.SellerId == sellerId && p.Sku != null && bundleSkus.Contains(p.Sku))
            .Select(p => new { p.Sku, p.ApprovalStatus, IsLive = p.Status == "active"
                && p.Listings.Any(listing => listing.Status == "active") })
            .ToDictionaryAsync(p => p.Sku!, cancellationToken);
        var activity = drafts.Select(draft =>
        {
            var approval = approvals.GetValueOrDefault(SellerBundleStock.Sku(draft.BundleDraftId));
            var status = draft.Status == "draft" ? "Draft" : approval?.ApprovalStatus switch
            {
                "approved" when approval.IsLive => "Published",
                "approved" => "Approved",
                "rejected" => "Rejected",
                _ => "Under review"
            };
            return new RecommendationActivity($"{draft.ProductName} + {draft.ComplementProductName}",
                $"{draft.LocationName} · {draft.Quantity:N0} bundles · {draft.BundlePrice:N2} JOD each",
                "Bundle", (long)draft.Quantity * (draft.ProductUnitsPerBundle + draft.ComplementUnitsPerBundle), status,
                draft.BundleDraftId, draft.Status == "draft");
        }).ToList();
        var lotDrafts = await db.Listings.AsNoTracking().Where(l => l.Product.SellerId == sellerId
                && l.Product.Status != "archived" && l.SellingMethod == "whole_lot" && l.Status == "draft")
            .OrderByDescending(l => l.ListingId).Take(8)
            .Select(l => new { l.Product.ProductName, l.LotUnits, l.ListingQuantity, Location = l.FulfillmentLocation!.Name })
            .ToListAsync(cancellationToken);
        activity.AddRange(lotDrafts.Select(l => new RecommendationActivity(l.ProductName, l.Location ?? "Stock location not set",
            "Whole-lot draft", l.LotUnits ?? l.ListingQuantity, "Draft")));
        var transfers = await db.InventoryMovements.AsNoTracking()
            .Where(m => m.Inventory.Product.SellerId == sellerId && m.MovementType == "location_transfer_out")
            .OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.MovementId).Take(8)
            .Select(m => new { m.Inventory.Product.ProductName, m.Reason, m.QuantityChange }).ToListAsync(cancellationToken);
        activity.AddRange(transfers.Select(m => new RecommendationActivity(m.ProductName, m.Reason ?? "Stock transfer",
            "Transfer", -(long)m.QuantityChange, "Completed")));
        return activity;
    }

    private static int BundlePilotCapacity(CatalogBundleAvailability stock, int unitsRequired)
    {
        if (unitsRequired < 1) return 0;
        if (stock.Delivered30Days == 0) return Math.Min(3, stock.Free / unitsRequired);
        var buffer = Math.Min(stock.Free, (long)Math.Ceiling(stock.Delivered30Days * 1.2d));
        return (int)((stock.Free - buffer) / unitsRequired);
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
            ModelState.AddModelError("Form.ComplementProductId", "Choose a different product as the bundle companion.");
        var products = await db.Products.Where(p => p.SellerId == sellerId && p.Status != "archived"
            && (p.ProductId == form.ProductId || p.ProductId == form.ComplementProductId)).ToListAsync(cancellationToken);
        if (!ModelState.IsValid)
        {
            var pageProducts = await db.Products.AsNoTracking().Where(p => p.SellerId == sellerId && p.Status != "archived")
                .OrderBy(p => p.ProductName).Select(p => new SellerProductOption(p.ProductId, p.ProductName, p.Sku,
                    p.CategoryId, p.Category.CategoryName)).ToListAsync(cancellationToken);
            var pairs = await db.SellerProductComplements.AsNoTracking().Where(c => c.SellerId == sellerId)
                .Include(c => c.Product).Include(c => c.ComplementProduct).ToListAsync(cancellationToken);
            return View("Complements", new SellerProductComplementsPage(pageProducts, pairs, form));
        }
        if (products.Count != 2 || products.Any(SellerBundleStock.IsBundle)) return NotFound();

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
        if (product is null || SellerBundleStock.IsBundle(product) || sourceLocationId == targetLocationId || locations.Count != 2) return NotFound();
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
        return View("TransferReview", page);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmTransfer([Bind(Prefix = "Form")] TransferReviewForm form, CancellationToken cancellationToken)
    {
        var sellerId = await ApprovedSellerId(cancellationToken);
        if (sellerId is null) return Forbid();
        if (form.SourceLocationId == form.TargetLocationId) return BadRequest();
        if (!ModelState.IsValid || form.Quantity <= 0)
        {
            if (form.Quantity <= 0) ModelState.AddModelError("Form.Quantity", "Enter a value of at least 1.");
            return await ReviewTransfer(form.ProductId, form.SourceLocationId, form.TargetLocationId, Math.Max(1, form.Quantity), cancellationToken);
        }
        await using var transaction = await Commerce.Lock(db);
        var product = await db.Products.Include(p => p.Inventory).SingleOrDefaultAsync(p => p.ProductId == form.ProductId
            && p.SellerId == sellerId && p.Status != "archived", cancellationToken);
        var locations = await db.SellerLocations.Where(l => l.SellerId == sellerId && l.IsActive
            && (l.LocationId == form.SourceLocationId || l.LocationId == form.TargetLocationId)).ToListAsync(cancellationToken);
        if (product is null || SellerBundleStock.IsBundle(product) || locations.Count != 2) return NotFound();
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
        var sourceFree = Math.Max(0, source.AvailableQuantity - source.ReservedQuantity);
        var target = await db.ProductLocationInventories.SingleOrDefaultAsync(i => i.ProductId == form.ProductId
            && i.LocationId == form.TargetLocationId, cancellationToken);
        var targetFree = target is null ? 0 : Math.Max(0, target.AvailableQuantity - target.ReservedQuantity);
        var targetIncoming = target?.IncomingQuantity ?? 0;
        if (form.Quantity > SafeTransferLimit(sourceFree, sourceSales, targetFree, targetIncoming, targetSales))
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

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> AcceptOutfitPair(long productId, long companionId, long locationId,
        int quantity, CancellationToken cancellationToken)
        => AcceptSuggestedPairAsync(productId, companionId, locationId, quantity,
            SellerBundleStock.OutfitReason, true, cancellationToken);

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> AcceptCatalogPair(long productId, long companionId, long locationId,
        int quantity, string? reason, CancellationToken cancellationToken)
        => AcceptSuggestedPairAsync(productId, companionId, locationId, quantity, reason, false, cancellationToken);

    private async Task<IActionResult> AcceptSuggestedPairAsync(long productId, long companionId, long locationId,
        int quantity, string? reason, bool outfitOnly, CancellationToken cancellationToken)
    {
        if (productId == companionId || quantity is < 1 or > 12 || string.IsNullOrWhiteSpace(reason) || reason.Length > 500)
            return BadRequest("Choose two different products and a valid bundle quantity.");
        var sellerId = await ApprovedSellerId(cancellationToken);
        if (sellerId is null) return Forbid();
        await using var transaction = await Commerce.Lock(db);
        var components = await db.Products.Where(p => p.SellerId == sellerId && p.Status != "archived"
                && p.ApprovalStatus != "rejected" && p.Listings.Any(l => l.Status != "archived")
                && (p.ProductId == productId || p.ProductId == companionId))
            .ToDictionaryAsync(p => p.ProductId, cancellationToken);
        if (!components.TryGetValue(productId, out var dress) || !components.TryGetValue(companionId, out var companion)
            || (outfitOnly && (!SellerBundleStock.IsDress(dress.ProductName) || !SellerBundleStock.IsSunglasses(companion.ProductName)))
            || components.Values.Any(SellerBundleStock.IsBundle)
            || !await db.SellerLocations.AnyAsync(l => l.LocationId == locationId && l.SellerId == sellerId && l.IsActive, cancellationToken))
            return NotFound();
        var stocked = await db.ProductLocationInventories.CountAsync(row => row.LocationId == locationId
            && (row.ProductId == productId || row.ProductId == companionId) && row.AvailableQuantity > row.ReservedQuantity,
            cancellationToken);
        if (stocked != 2) return Conflict("The two products need free stock at the selected location. Scan the catalog again.");
        var pair = await db.SellerProductComplements.SingleOrDefaultAsync(p => p.SellerId == sellerId
            && p.ProductId == productId && p.ComplementProductId == companionId, cancellationToken);
        if (pair is null)
        {
            pair = new SellerProductComplement
            {
                SellerId = sellerId.Value, ProductId = productId, ComplementProductId = companionId,
                ProductUnitsPerBundle = 1, ComplementUnitsPerBundle = 1,
                ConfirmedReason = reason.Trim(), CreatedAt = DateTime.UtcNow
            };
            db.SellerProductComplements.Add(pair);
        }
        pair.IsActive = true;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return RedirectToAction(nameof(ReviewBundle), new { complementId = pair.ComplementId, locationId, quantity });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> PrepareOutfitExample(long productId, CancellationToken cancellationToken)
    {
        var sellerId = await ApprovedSellerId(cancellationToken);
        if (sellerId is null) return Forbid();
        var locationId = await SellerOutfitExample.PrepareAsync(db, sellerId.Value, productId, cancellationToken);
        return locationId is null
            ? Conflict("The example needs an approved dress in stock and a store location.")
            : RedirectToAction(nameof(Center), new { productId, locationId });
    }

    private async Task<Dictionary<long, decimal?>> LoadBundleUnitPricesAsync(long? sellerId, long[] productIds,
        CancellationToken cancellationToken)
    {
        if (productIds.Length == 0) return [];
        return await db.Listings.AsNoTracking()
            .Where(l => productIds.Contains(l.ProductId) && l.Product.SellerId == sellerId
                && l.SellingMethod == "regular" && l.Status != "archived")
            .GroupBy(l => l.ProductId)
            .Select(group => new { ProductId = group.Key,
                Price = group.OrderByDescending(l => l.ListingId)
                    .Select(l => l.UnitPrice > 0 ? l.UnitPrice : null).First() })
            .ToDictionaryAsync(l => l.ProductId, l => l.Price, cancellationToken);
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
        long[] productIds = [pair.ProductId, pair.ComplementProductId];
        var inventory = await db.Inventories.AsNoTracking().Where(i => productIds.Contains(i.ProductId))
            .ToDictionaryAsync(i => i.ProductId, cancellationToken);
        var photos = await db.ProductImages.AsNoTracking().Where(i => productIds.Contains(i.ProductId) && i.IsPrimary)
            .Select(i => new { i.ProductId, i.ImageUrl }).ToListAsync(cancellationToken);
        var mainFree = Math.Min(Math.Max(0, (productStock?.AvailableQuantity ?? 0) - (productStock?.ReservedQuantity ?? 0)),
            Math.Max(0, (inventory.GetValueOrDefault(pair.ProductId)?.AvailableQuantity ?? 0) - (inventory.GetValueOrDefault(pair.ProductId)?.ReservedQuantity ?? 0)));
        var companionFree = Math.Min(Math.Max(0, (companionStock?.AvailableQuantity ?? 0) - (companionStock?.ReservedQuantity ?? 0)),
            Math.Max(0, (inventory.GetValueOrDefault(pair.ComplementProductId)?.AvailableQuantity ?? 0) - (inventory.GetValueOrDefault(pair.ComplementProductId)?.ReservedQuantity ?? 0)));
        var maximum = Math.Min(100000, Math.Min(mainFree / Math.Max(1, pair.ProductUnitsPerBundle),
            companionFree / Math.Max(1, pair.ComplementUnitsPerBundle)));
        var prices = await LoadBundleUnitPricesAsync(sellerId, productIds, cancellationToken);
        var pricing = BundlePricing.Calculate(prices.GetValueOrDefault(pair.ProductId),
            pair.ProductUnitsPerBundle, inventory.GetValueOrDefault(pair.ProductId)?.UnitCost,
            prices.GetValueOrDefault(pair.ComplementProductId),
            pair.ComplementUnitsPerBundle, inventory.GetValueOrDefault(pair.ComplementProductId)?.UnitCost);
        return View("BundleReview", new BundleReviewPage(pair.Product.ProductName, pair.ComplementProduct.ProductName, location.Name,
            productStock?.AvailableQuantity ?? 0, productStock?.ReservedQuantity ?? 0,
            companionStock?.AvailableQuantity ?? 0, companionStock?.ReservedQuantity ?? 0,
            pair.ProductUnitsPerBundle, pair.ComplementUnitsPerBundle, pair.ConfirmedReason, pricing,
            new BundleReviewForm { ComplementId = complementId, LocationId = locationId,
                Quantity = maximum > 0 ? Math.Clamp(quantity, 1, maximum) : 1, BundlePrice = price is > 0 and <= BundleReviewForm.MaximumPrice
                    ? price.Value : pricing.SuggestedPrice ?? 0m })
        {
            ProductPhotoUrl = ProductPresentation.SavedImage(pair.ProductId, photos.FirstOrDefault(i => i.ProductId == pair.ProductId)?.ImageUrl),
            ComplementPhotoUrl = ProductPresentation.SavedImage(pair.ComplementProductId, photos.FirstOrDefault(i => i.ProductId == pair.ComplementProductId)?.ImageUrl),
            MaximumBundles = maximum
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmBundle([Bind(Prefix = "Form")] BundleReviewForm form, CancellationToken cancellationToken)
    {
        var sellerId = await ApprovedSellerId(cancellationToken);
        if (sellerId is null) return Forbid();
        if (!ModelState.IsValid)
            return await ReviewBundle(form.ComplementId, form.LocationId, form.Quantity, form.BundlePrice, cancellationToken);
        await using var transaction = await Commerce.Lock(db);
        var pair = await db.SellerProductComplements.SingleOrDefaultAsync(c => c.ComplementId == form.ComplementId
            && c.SellerId == sellerId && c.IsActive, cancellationToken);
        var location = await db.SellerLocations.SingleOrDefaultAsync(l => l.LocationId == form.LocationId
            && l.SellerId == sellerId && l.IsActive, cancellationToken);
        if (pair is null || location is null) return NotFound();
        var products = await db.Products.Where(p => p.SellerId == sellerId && p.Status != "archived"
            && (p.ProductId == pair.ProductId || p.ProductId == pair.ComplementProductId))
            .Include(p => p.Inventory).ToListAsync(cancellationToken);
        if (products.Count != 2 || products.Any(p => p.ApprovalStatus == "rejected" || SellerBundleStock.IsBundle(p))) return NotFound();
        var primaryStock = await db.ProductLocationInventories.SingleOrDefaultAsync(i => i.ProductId == pair.ProductId
            && i.LocationId == form.LocationId, cancellationToken);
        var companionStock = await db.ProductLocationInventories.SingleOrDefaultAsync(i => i.ProductId == pair.ComplementProductId
            && i.LocationId == form.LocationId, cancellationToken);
        var mainUnits = checked(form.Quantity * pair.ProductUnitsPerBundle);
        var companionUnits = checked(form.Quantity * pair.ComplementUnitsPerBundle);
        var product = products.Single(p => p.ProductId == pair.ProductId);
        var companion = products.Single(p => p.ProductId == pair.ComplementProductId);
        if (primaryStock is null || companionStock is null || product.Inventory is null || companion.Inventory is null
            || primaryStock.AvailableQuantity - primaryStock.ReservedQuantity < mainUnits
            || companionStock.AvailableQuantity - companionStock.ReservedQuantity < companionUnits
            || product.Inventory.AvailableQuantity - product.Inventory.ReservedQuantity < mainUnits
            || companion.Inventory.AvailableQuantity - companion.Inventory.ReservedQuantity < companionUnits)
            return Conflict("Stock changed since review. No bundle was reserved; return to recommendations and review again.");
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
        var result = await PublishBundleAsync(draft.BundleDraftId, sellerId.Value, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SubmitBundle(long id, CancellationToken cancellationToken)
    {
        var sellerId = await ApprovedSellerId(cancellationToken);
        if (sellerId is null) return Forbid();
        await using var transaction = await Commerce.Lock(db);
        var result = await PublishBundleAsync(id, sellerId.Value, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    private async Task<IActionResult> PublishBundleAsync(long id, long sellerId, CancellationToken cancellationToken)
    {
        var draft = await db.SellerBundleDrafts.Include(d => d.Product.ProductImages).Include(d => d.ComplementProduct.ProductImages)
            .Include(d => d.Location).SingleOrDefaultAsync(d => d.BundleDraftId == id && d.SellerId == sellerId, cancellationToken);
        if (draft is null) return NotFound();
        if (draft.Status != "draft") return RedirectToAction(nameof(Center), new { productId = draft.ProductId, locationId = draft.LocationId });
        if (!draft.Location.IsActive || draft.Location.SellerId != sellerId
            || draft.Product.Status == "archived" || draft.ComplementProduct.Status == "archived"
            || draft.Product.ApprovalStatus == "rejected" || draft.ComplementProduct.ApprovalStatus == "rejected")
            return Conflict("The component products and fulfillment location must be available to submit this bundle.");

        var now = DateTime.UtcNow;
        var title = $"{draft.Product.ProductName} + {draft.ComplementProduct.ProductName}";
        var bundle = new Product
        {
            SellerId = sellerId, CategoryId = draft.Product.CategoryId,
            ProductName = title.Length <= 200 ? title : title[..200],
            Sku = SellerBundleStock.Sku(id),
            Description = $"Each bundle contains {draft.ProductUnitsPerBundle} × {draft.Product.ProductName} and "
                + $"{draft.ComplementUnitsPerBundle} × {draft.ComplementProduct.ProductName}.",
            ProductCondition = draft.Product.ProductCondition == draft.ComplementProduct.ProductCondition
                ? draft.Product.ProductCondition : "Good",
            Status = "active", ApprovalStatus = "approved", SubmittedAt = now, CreatedAt = now, UpdatedAt = now,
            Inventory = new Inventory { AvailableQuantity = draft.Quantity, LastUpdated = now }
        };
        var image = draft.Product.ProductImages.FirstOrDefault(i => i.IsPrimary);
        if (image is not null) bundle.ProductImages.Add(new ProductImage { ImageUrl = image.ImageUrl, IsPrimary = true });
        foreach (var other in draft.ComplementProduct.ProductImages.Where(i => i.IsPrimary))
            bundle.ProductImages.Add(new ProductImage { ImageUrl = other.ImageUrl, IsPrimary = image is null });
        bundle.Listings.Add(new Listing
        {
            FulfillmentLocationId = draft.LocationId, MinOrderQuantity = 1, UnitPrice = draft.BundlePrice,
            SellingMethod = "regular", ListingQuantity = draft.Quantity, Status = "active", PublishedAt = now
        });
        bundle.LocationInventories.Add(new ProductLocationInventory
        {
            LocationId = draft.LocationId, AvailableQuantity = draft.Quantity, LastUpdated = now
        });
        db.Products.Add(bundle);
        draft.Status = "submitted";
        await db.SaveChangesAsync(cancellationToken);
        return RedirectToAction("Index", "Market", new { offer = "bundle" });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelBundle(long id, CancellationToken cancellationToken)
    {
        var sellerId = await ApprovedSellerId(cancellationToken);
        if (sellerId is null) return Forbid();
        await using var transaction = await Commerce.Lock(db);
        var draft = await db.SellerBundleDrafts.SingleOrDefaultAsync(d => d.BundleDraftId == id
            && d.SellerId == sellerId && (d.Status == "draft" || d.Status == "submitted"), cancellationToken);
        if (draft is null) return NotFound();
        if (!await SellerBundleStock.ApplyReservationAsync(db, draft, draft.Quantity, cancellationToken: cancellationToken))
            return Conflict("Could not safely release this reservation because the stock ledger does not match. Contact support before adjusting it.");
        if (draft.Status == "submitted")
        {
            var sku = SellerBundleStock.Sku(draft.BundleDraftId);
            var bundle = await db.Products.Include(p => p.Listings).Include(p => p.Inventory).Include(p => p.LocationInventories)
                .SingleOrDefaultAsync(p => p.SellerId == sellerId && p.Sku == sku, cancellationToken);
            if (bundle is null) return Conflict("The bundle listing could not be found.");
            bundle.Status = "archived";
            bundle.UpdatedAt = DateTime.UtcNow;
            if (bundle.Inventory is not null) bundle.Inventory.AvailableQuantity = 0;
            foreach (var row in bundle.LocationInventories) row.AvailableQuantity = 0;
            foreach (var listing in bundle.Listings) { listing.Status = "archived"; listing.ListingQuantity = 0; }
        }
        draft.Status = "cancelled";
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
        if (product is null || SellerBundleStock.IsBundle(product) || location is null) return NotFound();
        var stock = await db.ProductLocationInventories.AsNoTracking().SingleOrDefaultAsync(i => i.ProductId == productId
            && i.LocationId == locationId, cancellationToken);
        var latest = product.Listings.MaxBy(l => l.ListingId);
        var unitPrice = latest is null ? null : latest.SellingMethod == "whole_lot"
            ? latest.LotPrice / Math.Max(1, latest.LotUnits ?? 1) : latest.UnitPrice;
        return View("BulkReview", new BulkListingReviewPage(product.ProductName, location.Name, stock?.AvailableQuantity ?? 0,
            stock?.ReservedQuantity ?? 0, Math.Max(1, quantity), unitPrice,
            new BulkListingReviewForm { ProductId = productId, LocationId = locationId,
                Quantity = Math.Max(1, quantity), LotPrice = Math.Max(0.01m, (unitPrice ?? 0.01m) * Math.Max(1, quantity)) }));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmBulkListing([Bind(Prefix = "Form")] BulkListingReviewForm form, CancellationToken cancellationToken)
    {
        var sellerId = await ApprovedSellerId(cancellationToken);
        if (sellerId is null) return Forbid();
        if (!ModelState.IsValid)
            return await ReviewBulkListing(form.ProductId, form.LocationId, form.Quantity, cancellationToken);
        await using var transaction = await Commerce.Lock(db);
        var product = await db.Products.Include(p => p.Inventory).SingleOrDefaultAsync(p => p.ProductId == form.ProductId
            && p.SellerId == sellerId && p.Status != "archived", cancellationToken);
        var location = await db.SellerLocations.SingleOrDefaultAsync(l => l.LocationId == form.LocationId
            && l.SellerId == sellerId && l.IsActive, cancellationToken);
        if (product is null || SellerBundleStock.IsBundle(product) || location is null) return NotFound();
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
            var product = await Products.Include(p => p.Listings).SingleOrDefaultAsync(p => p.ProductId == id);
            if (product is null) return NotFound();
            var listing = product.Listings.MaxBy(l => l.ListingId);
            var salesAndStock = await forecasts.BuildAsync(seller, id, null, 30);
            if (salesAndStock is null) return NotFound();
            form = new SurplusForm
            {
                Name = product.ProductName, CategoryId = product.CategoryId,
                Quantity = Math.Max(0, salesAndStock.Available - salesAndStock.Reserved),
                Price = listing is null ? 0 : Commerce.Price(listing) / Commerce.UnitsPerPurchase(listing),
                AgeDays = Math.Clamp((DateTime.UtcNow - (listing?.PublishedAt ?? product.CreatedAt)).Days, 0, 3650),
                RecentSales = salesAndStock.SalesLast30Days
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
            selectedProduct = await Products.Include(p => p.Listings)
                .SingleOrDefaultAsync(p => p.ProductId == productId.Value, cancellationToken);
            if (selectedProduct is null) return NotFound();
            var listing = selectedProduct.Listings.MaxBy(l => l.ListingId);
            var salesAndStock = await forecasts.BuildAsync(seller, selectedProduct.ProductId, null, 30, cancellationToken);
            if (salesAndStock is null) return NotFound();
            form.Name = selectedProduct.ProductName;
            form.CategoryId = selectedProduct.CategoryId;
            form.Quantity = Math.Max(0, salesAndStock.Available - salesAndStock.Reserved);
            if (listing is not null && Commerce.Price(listing) > 0)
                form.Price = Commerce.Price(listing) / Commerce.UnitsPerPurchase(listing);
            form.AgeDays = Math.Clamp((DateTime.UtcNow - (listing?.PublishedAt ?? selectedProduct.CreatedAt)).Days, 0, 3650);
            form.Condition = selectedProduct.ProductCondition is "Good" or "Fair" ? selectedProduct.ProductCondition : "New";
            form.RecentSales = salesAndStock.SalesLast30Days;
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
        var (low, midpoint, high) = DemandForecastService.CalculateRange(form.RecentSales, form.HorizonDays);
        SurplusAiResult recommendation;
        try
        {
            recommendation = await ai.AnalyzeSurplusAsync(store, new SurplusAiRequest(
                form.Name.Trim(), form.Quantity, form.Price > 0 ? form.Price : null, form.RecentSales,
                form.HorizonDays, form.AgeDays, form.Condition, selectedProduct is not null,
                low, midpoint, high), cancellationToken,
                Request.Cookies["stockMindLanguage"]?.Equals("ar", StringComparison.OrdinalIgnoreCase) == true ? "Arabic" : "English");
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

        var risk = midpoint is null ? "Insufficient data" : (recommendation.Risk ?? "").Trim() switch
        {
            "High" => "High", "Moderate" => "Moderate", "Low" => "Low", _ => "Insufficient data"
        };
        var action = Limit(recommendation.Recommendation, 100);
        var confidence = midpoint is not null && recommendation.Confidence is int rating
            ? Math.Clamp(rating, 0, 100) : (int?)null;
        var forecast = new SurplusForecast(form.RecentSales, form.HorizonDays, midpoint, low, high, risk,
            Limit(recommendation.Reasoning, 1200), confidence, ai.Model,
            Limit(recommendation.PricingGuidance, 500), selectedProduct is not null)
        {
            UsesSalesRunRate = true
        };
        var row = new RecommendationAnalysis
        {
            SellerId = seller, InventoryProductId = selectedProduct?.ProductId, ProductName = form.Name.Trim(),
            QuantityOnHand = form.Quantity, SalesPerWeek = form.RecentSales * 7m / 30m,
            SuggestedAction = action, Photo = photo, PhotoType = type,
            ProductImageUrl = photo is null && selectedProduct is not null
                ? Url.Action("ProductPhoto", "Market", new { id = selectedProduct.ProductId }) : null,
            ForecastJson = JsonSerializer.Serialize(forecast),
            AnalysisJson = JsonSerializer.Serialize(new { form.CategoryId, form.Price, form.Condition, form.AgeDays,
                SalesAreFromOrderHistory = selectedProduct is not null })
        };
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            if (!await SellerSubscriptions.ConsumeAiTrial(db, seller, environment.IsDevelopment(), cancellationToken))
                return ChoosePlan(productId);
            db.RecommendationAnalyses.Add(row);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is DbUpdateException or CommerceBusyException
            || ex is Microsoft.Data.SqlClient.SqlException { Number: -2 or 1205 or 1222 })
        {
            db.ChangeTracker.Clear();
            ModelState.AddModelError("", "The report could not be saved right now. Your inputs are still here. Please retry; select the photo again if needed.");
            return await Show(form, seller);
        }
        return RedirectToAction(nameof(Report), new { id = row.RecommendationId });
    }

    private Task<bool> IsApprovedSeller(CancellationToken cancellationToken = default) => db.SellerProfiles.AsNoTracking()
        .AnyAsync(s => s.UserId == UserId && s.VerificationStatus == "approved", cancellationToken);

    public async Task<IActionResult> Report(long id)
    {
        var analysis = await Mine.SingleOrDefaultAsync(r => r.RecommendationId == id);
        if (analysis is null) return NotFound();
        var forecast = ReadConsistentForecast(analysis);
        var inputs = SurplusAnalysisContext.Read(analysis.AnalysisJson);
        ViewBag.Forecast = forecast;
        ViewBag.AnalysisInputs = inputs;
        ViewBag.CategoryName = inputs?.CategoryId is int categoryId
            ? await db.Categories.AsNoTracking().Where(c => c.CategoryId == categoryId).Select(c => c.CategoryName).SingleOrDefaultAsync()
            : null;
        return View(analysis);
    }

    [HttpGet, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> ReportTranslation(long id, string language,
        [FromServices] IDistributedCache cache, CancellationToken cancellationToken)
    {
        if (language is not ("ar" or "en")) return BadRequest();
        var analysis = await Mine.SingleOrDefaultAsync(r => r.RecommendationId == id, cancellationToken);
        if (analysis is null) return NotFound();

        var cacheKey = $"surplus-report-translation-v2:{analysis.SellerId}:{id}:{language}";
        var cached = await cache.GetStringAsync(cacheKey, cancellationToken);
        if (cached is not null) return Content(cached, "application/json");

        var forecast = ReadConsistentForecast(analysis);
        var fields = new Dictionary<string, string?>
        {
            ["productName"] = analysis.ProductName,
            ["recommendation"] = analysis.SuggestedAction,
            ["reasoning"] = forecast?.Reasoning,
            ["pricingGuidance"] = forecast?.PricingGuidance
        };
        var inputs = SurplusAnalysisContext.Read(analysis.AnalysisJson);
        if (inputs?.CategoryId is int categoryId)
            fields["categoryName"] = await db.Categories.AsNoTracking().Where(c => c.CategoryId == categoryId)
                .Select(c => c.CategoryName).SingleOrDefaultAsync(cancellationToken);

        var result = fields.Where(field => !string.IsNullOrWhiteSpace(field.Value))
            .ToDictionary(field => field.Key, field => field.Value!);
        var needsTranslation = result.Where(field => LocalSellerAiService.NeedsReportTranslation(field.Value, language))
            .ToDictionary(field => field.Key, field => field.Value);
        if (needsTranslation.Count > 0)
        {
            try
            {
                var translated = await ai.TranslateReportTextAsync(needsTranslation, language, cancellationToken);
                foreach (var (key, value) in translated) result[key] = value;
            }
            catch (Exception ex) when ((ex is HttpRequestException or InvalidOperationException or OperationCanceledException)
                && !cancellationToken.IsCancellationRequested)
            {
                return StatusCode(StatusCodes.Status503ServiceUnavailable);
            }
        }

        await cache.SetStringAsync(cacheKey, JsonSerializer.Serialize(result),
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromDays(7) }, cancellationToken);
        return Json(result);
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
        ViewBag.ProductPhotoUrl = productId is long selectedProductId
            && await Products.AnyAsync(product => product.ProductId == selectedProductId)
                ? Url.Action("ProductPhoto", "Market", new { id = selectedProductId }) : null;
        var seller = await SellerSubscriptions.SellerId(db, UserId);
        ViewBag.FreeTrialsRemaining = await SellerSubscriptions.FreeTrialsRemaining(db, seller);
        ViewBag.PremiumActive = await SellerSubscriptions.HasPremium(db, seller, DateTime.UtcNow, environment.IsDevelopment());
        ViewBag.Categories = await db.Categories.AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.CategoryName).ToListAsync();
        ViewBag.Listings = await Products.OrderBy(p => p.ProductName).Select(p => new SellerAnalysisSummary(p.ProductId, p.ProductName, null)).ToListAsync();
        ViewBag.History = await Mine.OrderByDescending(r => r.RecommendationId)
            .Select(r => new SellerAnalysisSummary(r.RecommendationId, r.ProductName, r.SuggestedAction)).Take(20).ToListAsync();
        return View("Index", form);
    }

    private static SurplusForecast? ReadConsistentForecast(RecommendationAnalysis analysis)
    {
        var saved = SurplusForecast.Read(analysis.ForecastJson);
        if (saved?.UsesSalesRunRate != true) return saved;
        var request = new SurplusAiRequest(analysis.ProductName, analysis.QuantityOnHand ?? 0, null,
            saved.RecentSales, saved.HorizonDays, 0, "", saved.SalesAreFromOrderHistory,
            saved.Low, saved.Midpoint, saved.High);
        var grounded = LocalSellerAiService.GroundSurplusResult(request,
            new SurplusAiResult(analysis.SuggestedAction ?? "", saved.Reasoning ?? "", saved.Risk,
                saved.Confidence, saved.PricingGuidance), false);
        analysis.SuggestedAction = grounded.Recommendation;
        return saved with { Reasoning = grounded.Reasoning, Risk = grounded.Risk,
            Confidence = grounded.Confidence, PricingGuidance = grounded.PricingGuidance };
    }

    private static string Limit(string? value, int maximum) => string.IsNullOrWhiteSpace(value)
        ? "" : value.Trim()[..Math.Min(value.Trim().Length, maximum)];
}
