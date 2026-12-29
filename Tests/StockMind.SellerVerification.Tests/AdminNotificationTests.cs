using Microsoft.EntityFrameworkCore;
using StockMind.Services;
using Xunit;

namespace StockMind.SellerVerification.Tests;

public sealed class AdminNotificationTests
{
    [Theory]
    [InlineData("Order", "orders")]
    [InlineData("Product", "products")]
    [InlineData("ListingPhoto", "products")]
    [InlineData("DeliveryReceipt", "deliveries")]
    [InlineData("DeliveryIssue", "deliveries")]
    [InlineData("DeliveryTicketMessage", "deliveries")]
    [InlineData("SellerVerificationRequest", "applications")]
    [InlineData("InventoryMovement", "sales")]
    [InlineData("ProductLocationInventory", "sales")]
    [InlineData("SellerBundleDraft", "sales")]
    [InlineData("Payment", "finance")]
    [InlineData("Subscription", "finance")]
    [InlineData("SellerConversationMessage", "messages")]
    [InlineData("SiteFeedback", "feedback")]
    [InlineData("CartItem", "activity")]
    [InlineData("Favorite", "activity")]
    [InlineData("User", "users")]
    public void Customer_changes_have_a_sidebar_destination(string entity,string section)
    {
        foreach (var state in new[] {EntityState.Added,EntityState.Modified,EntityState.Deleted})
            Assert.True(AdminActivityInterceptor.Describe([(entity,state)]).ContainsKey(section));
    }

    [Fact]
    public void Checkout_groups_related_rows_without_duplicate_events()
    {
        var changes = AdminActivityInterceptor.Describe([
            ("Order",EntityState.Added),("OrderItem",EntityState.Added),
            ("OrderItem",EntityState.Added),("Payment",EntityState.Added),
            ("CartItem",EntityState.Deleted),("Notification",EntityState.Added)]);
        Assert.Equal(3,changes.Count);
        Assert.Equal("Order updated",changes["orders"]);
        Assert.True(changes.ContainsKey("finance"));
        Assert.True(changes.ContainsKey("activity"));
    }

    [Fact]
    public void Reading_pages_and_notification_updates_do_not_generate_activity()
    {
        Assert.Empty(AdminActivityInterceptor.Describe([
            ("Order",EntityState.Unchanged),("Product",EntityState.Detached),
            ("Notification",EntityState.Modified),("DeliveryOtp",EntityState.Added),
            ("AuditLog",EntityState.Added),("PasswordResetToken",EntityState.Modified)]));
    }

    [Theory]
    [InlineData("order","orders")]
    [InlineData("seller-application","applications")]
    [InlineData("seller-message:123","messages")]
    [InlineData("delivery-receipt","deliveries")]
    [InlineData("admin-activity:products","products")]
    [InlineData("admin-activity:users","users")]
    [InlineData(null,"activity")]
    public void Existing_and_new_notifications_share_the_correct_counter(string? type,string section)
        => Assert.Equal(section,AdminNotifications.Section(type));

    [Fact]
    public void Section_links_remain_local_and_unknown_sections_use_the_inbox()
    {
        Assert.Equal("/Orders/AdminList",AdminNotifications.Destination("orders"));
        Assert.Equal("/Profile/Notifications",AdminNotifications.Destination("https://example.com"));
        Assert.Equal("orders",AdminNotifications.SidebarSection("Orders","AdminList"));
        Assert.Equal("all",AdminNotifications.SidebarSection("Profile","Notifications"));
        Assert.Null(AdminNotifications.SidebarSection("Admin","Settings"));
    }
}
