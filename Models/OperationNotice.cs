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
        "delivery-schedule-invalid" => "Choose between 1 and 5 days for delivery.",
        "delivery-schedule-closed" => "Delivery estimates can be changed while the order is processing.",
        "delivery-schedule-required" => "Set the delivery estimate before dispatching this order.",
        "shipment-shipped" => "The shipment was marked as shipped and the customer can now follow its progress.",
        "shipment-delivered" => "The shipment was marked as delivered. The customer can now leave feedback.",
        "cash-confirmed" => "Cash payment was confirmed and the order record is up to date.",
        "password-reset" => "Your password has been updated. Sign in using your new password.",
        "google-unavailable" => "Google sign-in is unavailable right now. You can sign in with your Stock Mind password.",
        "google-failed" => "Google could not verify access to this Stock Mind account. Try again with its Google account or use your Stock Mind password.",
        "google-registration-required" => "Create a StockMind account first using the same email as your Google account, then return here to continue with Google.",
        "google-role-required" => "Choose Buyer or Seller before continuing with Google.",
        "google-role-mismatch" => "This Google account cannot continue with the selected role. Choose the role assigned to your Stock Mind account or use password sign-in.",
        _ => null
    };
}


