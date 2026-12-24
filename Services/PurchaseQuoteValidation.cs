using StockMind.Models;

namespace StockMind.Services;

public static class PurchaseQuoteValidation
{
    public static IEnumerable<(string Field, string English, string Arabic)> Check(PurchaseForm form, DateOnly today)
    {
        var p = form.Planning;
        if (!string.IsNullOrWhiteSpace(form.ProductName) && !form.ProductName.Any(char.IsLetter))
            yield return (nameof(form.ProductName), "Enter a product name with letters.", "أدخلي اسم منتج يحتوي على حروف.");
        if (form.ConfirmedCustomerUnits > form.Quantity)
            yield return (nameof(form.ConfirmedCustomerUnits), "Confirmed units cannot exceed the planned quantity.", "الوحدات المؤكدة لا يمكن أن تتجاوز الكمية المخططة.");
        if ((!string.IsNullOrWhiteSpace(form.ComparableProduct) || form.ComparableUnitsSold30Days.HasValue)
            && (form.ComparableProduct is null || !form.ComparableProduct.Any(char.IsLetter)))
            yield return (nameof(form.ComparableProduct), "Enter the name of a comparable product, including letters.", "أدخلي اسم المنتج المشابه بحروف.");
        if (form.NeededBy is DateOnly deadline && form.SupplierLeadTimeDays is >= 0 and <= 365
            && today.AddDays(form.SupplierLeadTimeDays + (p.Channel == PurchaseChannel.StockMind
                ? Math.Clamp(p.DeliveryDays.GetValueOrDefault(), 0, 365) : 0)) > deadline)
            yield return (nameof(form.NeededBy), "The order cannot arrive by this date.", "الطلب لن يصل بحلول هذا التاريخ.");
    }
}
