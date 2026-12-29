using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using StockMind.Data;

namespace StockMind.Services;

/// <summary>Persists notifications in the same SaveChanges transaction as customer changes.</summary>
public sealed class AdminActivityInterceptor(IHttpContextAccessor accessor) : SaveChangesInterceptor
{
    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
        InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is StockMindDb db && accessor.HttpContext is { } http
            && !HttpMethods.IsGet(http.Request.Method) && !HttpMethods.IsHead(http.Request.Method)
            && !HttpMethods.IsOptions(http.Request.Method)
            && (http.User.IsInRole("buyer") || http.User.IsInRole("seller")))
        {
            db.ChangeTracker.DetectChanges();
            var changes = Describe(db.ChangeTracker.Entries().Select(e => (e.Metadata.ClrType.Name, e.State)));
            if (changes.Count > 0)
            {
                var actor = http.User.FindFirstValue(ClaimTypes.Name) ?? "Marketplace user";
                var role = http.User.IsInRole("seller") ? "Seller" : "Buyer";
                foreach (var change in changes)
                    await AdminNotifications.QueueActivityAsync(db, change.Key, change.Value,
                        role + ": " + actor, cancellationToken);
            }
        }
        return result;
    }

    public static IReadOnlyDictionary<string,string> Describe(IEnumerable<(string Entity, EntityState State)> changes)
    {
        var groups = changes.Where(c => c.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Select(c => EntityActivity(c.Entity)).Where(c => c.HasValue).Select(c => c!.Value)
            .GroupBy(c => c.Section);
        return groups.ToDictionary(g => g.Key, g => string.Join(", ",g.Select(x => x.Label).Distinct()));
    }

    private static (string Section,string Label)? EntityActivity(string entity) => entity switch
    {
        "User" or "RegistrationProfile" or "UserPreference" or "Address" or "GoogleAccountLink" => ("users","Account details updated"),
        "SellerVerificationRequest" or "SellerVerificationDocument" => ("applications","Seller verification updated"),
        "Product" or "Listing" or "ProductImage" or "ListingPhoto" => ("products","Product listing updated"),
        "Inventory" or "InventoryMovement" or "ProductLocationInventory" or "SellerLocation" or "SellerProfile" or "SellerProductComplement" => ("sales","Store or stock updated"),
        "Order" or "OrderItem" => ("orders","Order updated"),
        "Shipment" or "ShipmentEvent" or "DeliveryReceipt" or "DeliveryIssue" or "DeliveryTicketMessage" => ("deliveries","Delivery updated"),
        "Payment" or "Subscription" or "SellerFreePlan" or "FinancialRecords" => ("finance","Payment or AI plan updated"),
        "SellerConversation" or "SellerConversationMessage" or "SupportTicket" => ("messages","Seller support updated"),
        "SiteFeedback" or "Review" => ("feedback","Feedback submitted or updated"),
        "AdvisorAnalysis" or "RecommendationAnalysis" or "SellerBundleDraft" => ("sales","AI analysis or stock action saved"),
        "Cart" or "CartItem" => ("activity","Shopping cart updated"),
        "Favorite" => ("activity","Favorites updated"),
        "CustomerAIMessage" or "CustomerAIFeedback" => ("activity","AI assistant activity"),
        _ => null
    };
}
