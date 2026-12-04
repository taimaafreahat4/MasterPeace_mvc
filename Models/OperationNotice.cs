namespace StockMind.Models;

public static class OperationNotice
{
    public static string? Text(string code) => code switch
    {
        "product-submitted" => "Product saved and submitted for approval.",
        "bulk-draft-created" => "The private bulk listing draft was created. Review it in your seller listings before publishing.",
        "plan-scheduled" => "There is already a scheduled subscription.",
        "plan-requested" => "Subscription requested. Contact support to arrange payment.",
        "analysis-saved" => "Purchase analysis saved.",
        "settings-saved" => "Your preferences were saved.",
        "profile-saved" => "Profile saved.",
        "ticket-submitted" => "Your support ticket was submitted.",
        "quantity-unavailable" => "That quantity is unavailable. Check the minimum and available stock.",
        "stock-changed" => "Stock changed. Update your cart.",
        "order-total-limit" => "This order exceeds the supported total. Split it into smaller orders.",
        "seller-pending" => "Approve the seller before publishing their product.",
        "seller-approved" => "Seller approved. Their store can now appear in the marketplace.",
        "seller-rejected" => "Seller rejected. Their store remains hidden from the marketplace.",
        "seller-approval-required" => "Your seller account is awaiting admin approval. Selling tools will unlock after approval.",
        "delivery-scheduled" => "The delivery estimate was saved and shared with the customer.",
        "delivery-schedule-invalid" => "Choose a delivery time within the next five days.",
        "delivery-schedule-required" => "Set the delivery estimate before dispatching this order.",
        "password-reset" => "Your password has been updated. Sign in using your new password.",
        _ => null
    };
}


