using Microsoft.EntityFrameworkCore;
using StockMind.Data;
using StockMind.Models;
using StockMind.Models.Database;

namespace StockMind.Services;

public sealed partial class CustomerAIService
{
    public async Task<string> ApplyCopilotAsync(long userId, long messageId, CopilotProposal plan, bool undo, CancellationToken ct)
    {
        if (!IsAvailable || !plan.Ready) throw new InvalidOperationException("This preview is unavailable.");
        await using var transaction = await Commerce.Lock(db);
        var message = await db.CustomerAIMessages.Include(m => m.Conversation).SingleOrDefaultAsync(m => m.MessageId == messageId
            && m.Role == "assistant" && m.Conversation.UserId == userId && !m.Conversation.IsArchived, ct);
        var expected = undo ? "copilot_confirmed" : "completed";
        if (message is null || message.Status != expected || DateTime.UtcNow - message.CreatedAt > TimeSpan.FromHours(1))
            throw new InvalidOperationException("This preview has expired or was already used.");
        if (undo && plan.Kind != "price") throw new InvalidOperationException("Only price adjustments can be undone here.");
        var seller = await db.SellerProfiles.SingleOrDefaultAsync(s => s.UserId == userId && s.VerificationStatus == "approved" && s.User.AccountStatus == "active", ct)
            ?? throw new InvalidOperationException("An approved seller account is required.");
        var url = "/Seller/Listings";
        if (plan.Kind == "listing")
        {
            var draft = plan.Listing;
            if (draft is null || string.IsNullOrWhiteSpace(draft.Name) || draft.Name.Length > 200 || draft.Description.Length > 4000
                || draft.Price is not (> 0 and <= 100000) || draft.Quantity is not (> 0 and <= 100000)
                || draft.CategoryId is null || draft.Condition is not ("New" or "Like new" or "Good" or "Refurbished"))
                throw new InvalidOperationException("Complete the product details first.");
            var categories = await db.Categories.AsNoTracking().Where(c => c.IsActive).ToListAsync(ct);
            var department = SellerCatalog.MatchStoreCategory(categories, seller.BusinessCategory);
            if (department is null || !CategoryTree.Descendants(categories, department.CategoryId).Contains(draft.CategoryId.Value))
                throw new InvalidOperationException("The selected category is outside your store department.");
            var key = plan.ImageUrl?.StartsWith("/api/customer-ai/images/", StringComparison.Ordinal) == true ? plan.ImageUrl["/api/customer-ai/images/".Length..] : null;
            var attachment = key is null ? null : await db.CustomerAIAttachments.AsNoTracking().SingleOrDefaultAsync(a => a.StorageKey == key && a.Message.ConversationId == message.ConversationId
                && a.Message.Conversation.UserId == userId, ct);
            var image = attachment is null ? null : await storage.ReadUploadAsync(attachment.StorageKey, ct);
            if (image is null || image.Bytes.Length > 5 * 1024 * 1024) throw new InvalidOperationException("Attach a valid product photo up to 5 MB.");
            var now = DateTime.UtcNow;
            var whole = draft.WholeLot == true;
            var quantity = draft.Quantity.Value;
            var product = new Product { SellerId = seller.SellerId, CategoryId = draft.CategoryId.Value, ProductName = draft.Name.Trim(),
                Description = draft.Description, ProductCondition = draft.Condition, Status = "draft", ApprovalStatus = "pending",
                SubmittedAt = now, CreatedAt = now, UpdatedAt = now, Inventory = new Inventory { AvailableQuantity = quantity, LastUpdated = now } };
            product.Inventory.InventoryMovements.Add(new InventoryMovement { MovementType = "adjustment", QuantityChange = quantity, Reason = "Copilot confirmed initial stock" });
            product.Listings.Add(new Listing { Status = "draft", SellingMethod = whole ? "whole_lot" : "regular", UnitPrice = whole ? null : draft.Price,
                LotPrice = whole ? decimal.Round(draft.Price.Value * quantity, 2) : null, LotUnits = whole ? quantity : null,
                ListingQuantity = quantity, MinOrderQuantity = 1 });
            if (product.Listings.Single().LotPrice > 9999999999.99m) throw new InvalidOperationException("The lot price is above the supported limit.");
            db.Products.Add(product);
            await db.SaveChangesAsync(ct);
            product.ProductImages.Add(new ProductImage { ImageUrl = $"/Market/ProductPhoto/{product.ProductId}", IsPrimary = true });
            db.ListingPhotos.Add(new ListingPhoto { ProductId = product.ProductId, Content = image.Bytes, ContentType = image.MimeType });
            await SellerLocationInventory.EnsureSynchronizedAsync(db, seller.SellerId, product.ProductId, product.Inventory, ct);
            url = $"/Seller/Listings?edit={product.ProductId}#listing-form";
        }
        else
        {
            if (plan.Changes.Count is < 1 or > 100) throw new InvalidOperationException("Invalid preview.");
            var ids = plan.Changes.Select(c => c.ProductId).Distinct().ToArray();
            var owned = await db.Products.Include(p => p.Inventory).Include(p => p.Listings).Where(p => ids.Contains(p.ProductId)
                && p.SellerId == seller.SellerId && p.Status != "archived").ToDictionaryAsync(p => p.ProductId, ct);
            if (owned.Count != ids.Length || owned.Values.Any(SellerBundleStock.IsBundle)) throw new InvalidOperationException("One or more products are no longer editable.");
            foreach (var change in plan.Changes)
            {
                var product = owned[change.ProductId];
                if (plan.Kind == "price")
                {
                    var listing = product.Listings.SingleOrDefault(l => l.ListingId == change.ListingId && l.Status == "active");
                    var before = undo ? change.After : change.Before;
                    var after = undo ? change.Before : change.After;
                    if (listing is null || Commerce.Price(listing) != before || after <= 0 || (listing.SellingMethod == "whole_lot") != change.WholeLot)
                        throw new InvalidOperationException("A price has changed since the preview. Prepare a fresh preview.");
                    if (change.WholeLot) listing.LotPrice = after; else listing.UnitPrice = after;
                }
                else if (plan.Kind == "stock")
                {
                    if (change.After is < 0 or > 100000 || change.After != decimal.Truncate(change.After)) throw new InvalidOperationException("Invalid physical stock count.");
                    var inventory = product.Inventory ??= new Inventory { LastUpdated = DateTime.UtcNow };
                    var rows = await db.ProductLocationInventories.Include(r => r.Location).Where(r => r.ProductId == product.ProductId && r.Location.IsActive && r.Location.SellerId == seller.SellerId).ToListAsync(ct);
                    var row = rows.SingleOrDefault(r => r.LocationId == change.LocationId);
                    if (change.LocationId.HasValue && row is null || !change.LocationId.HasValue && rows.Count > 0)
                        throw new InvalidOperationException("Stock locations changed. Prepare a new count.");
                    if ((row?.AvailableQuantity ?? inventory.AvailableQuantity) != change.Before || change.After < (row?.ReservedQuantity ?? inventory.ReservedQuantity))
                        throw new InvalidOperationException("Stock or reservations changed. Prepare a new count.");
                    if (row is not null)
                    {
                        row.AvailableQuantity = (int)change.After;
                        row.LastUpdated = DateTime.UtcNow;
                        inventory.AvailableQuantity = rows.Sum(r => r.AvailableQuantity);
                        inventory.ReservedQuantity = rows.Sum(r => r.ReservedQuantity);
                    }
                    else
                    {
                        inventory.AvailableQuantity = (int)change.After;
                        await SellerLocationInventory.EnsureSynchronizedAsync(db, seller.SellerId, product.ProductId, inventory, ct);
                    }
                    inventory.LastUpdated = DateTime.UtcNow;
                    inventory.InventoryMovements.Add(new InventoryMovement { MovementType = "location_adjustment", LocationId = row?.LocationId,
                        QuantityChange = (int)(change.After - change.Before), Reason = "Copilot confirmed physical count" });
                    url = "/SellerLocations";
                }
                else if (plan.Kind == "surplus")
                {
                    var listing = product.Listings.SingleOrDefault(l => l.ListingId == change.ListingId && l.Status == "active");
                    if (listing is null || product.Inventory is null || change.Quantity is not (> 0 and <= 100000) || change.After <= 0
                        || (change.WholeLot ? Commerce.UnitPrice(listing) * change.Quantity.Value : Commerce.UnitPrice(listing)) != change.Before
                        || product.Inventory.AvailableQuantity - product.Inventory.ReservedQuantity < change.Quantity.Value)
                        throw new InvalidOperationException("The listing or available stock changed. Prepare a fresh preview.");
                    if (listing.FulfillmentLocationId is long locationId && !await db.ProductLocationInventories.AnyAsync(r => r.ProductId == product.ProductId && r.LocationId == locationId
                        && r.Location.IsActive && r.AvailableQuantity - r.ReservedQuantity >= change.Quantity.Value, ct)) throw new InvalidOperationException("The branch no longer has enough stock.");
                    listing.SellingMethod = change.WholeLot ? "whole_lot" : "regular";
                    listing.UnitPrice = change.WholeLot ? null : change.After;
                    listing.LotPrice = change.WholeLot ? change.After : null;
                    listing.LotUnits = change.WholeLot ? change.Quantity : null;
                    listing.ListingQuantity = change.Quantity.Value;
                    listing.MinOrderQuantity = 1;
                    listing.Status = "draft";
                    listing.PublishedAt = null;
                    product.Status = "draft";
                    product.ApprovalStatus = "pending";
                    product.SubmittedAt = DateTime.UtcNow;
                    product.ReviewedAt = null;
                    product.ReviewedByUserId = null;
                    product.RejectionReason = null;
                }
                else throw new InvalidOperationException("Unknown command.");
                product.UpdatedAt = DateTime.UtcNow;
            }
        }
        message.Status = undo ? "copilot_undone" : "copilot_confirmed";
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return url;
    }
}
