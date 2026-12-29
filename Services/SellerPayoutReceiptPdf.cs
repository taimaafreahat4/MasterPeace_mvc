using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using StockMind.Models.Database;

namespace StockMind.Services;

public sealed class SellerPayoutReceiptPdf
{
    private static readonly Lazy<bool> FontsReady = new(() => {
        using var font = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "App_Data", "Fonts", "NotoNaskhArabic-Regular.ttf"));
        QuestPDF.Drawing.FontManager.RegisterFontFromStream(font);
        return true;
    });
    public static bool IsConfirmed(SellerPayout p) => p.Status == "SUCCESS" && p.PaidAt != null
        && !string.IsNullOrWhiteSpace(p.BatchId) && !string.IsNullOrWhiteSpace(p.ItemId);
    public static string Number(SellerPayout p) => "SM-PAYOUT-" + p.Id.ToString("N").ToUpperInvariant();
    public static string Filename(SellerPayout p) => Number(p) + ".pdf";

    public byte[] Create(SellerPayout p, MonthlyFinancialStatement s)
    {
        if (!IsConfirmed(p)) throw new InvalidOperationException("PayPal has not confirmed receipt of this payout.");
        if (s.StatementId != p.StatementId || s.SellerId != p.SellerId) throw new InvalidOperationException("Statement mismatch.");
        _ = FontsReady.Value;
        string Money(decimal v) => v.ToString("N2", CultureInfo.InvariantCulture);
        return Document.Create(d => d.Page(page => {
            page.Size(PageSizes.A4); page.Margin(40);
            page.DefaultTextStyle(x => x.FontFamily("Lato", "Noto Naskh Arabic").FontSize(11).FontColor("#122347"));
            page.Header().Column(c => {
                c.Item().Text("StockMind").Bold().FontSize(27).FontColor("#7135e8");
                c.Item().Text(p.Environment == "Live" ? "Seller payout receipt" : "TEST PAYOUT RECEIPT — NO REAL MONEY").Bold().FontSize(19);
            });
            page.Content().PaddingTop(28).Column(c => {
                c.Spacing(14);
                c.Item().Text(Number(p)).FontSize(9);
                c.Item().Text("PayPal confirmed successful payment to the seller.").Bold();
                c.Item().Text("Store: " + s.StoreNameSnapshot);
                c.Item().Text(p.TestDay is DateTime day
                    ? "Daily test date: " + day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                    : "Sales month: " + s.StatementMonth.ToString("MMMM yyyy", CultureInfo.InvariantCulture));
                c.Item().Text("PayPal recipient: " + p.RecipientEmail);
                c.Item().Text("Confirmed (UTC): " + p.PaidAt!.Value.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
                c.Item().LineHorizontal(1).LineColor("#e6dff5");
                c.Item().Text("Net product sales: JOD " + Money(s.NetProductSales));
                c.Item().Text("Platform retains 30%: JOD " + Money(s.CommissionAmount));
                c.Item().Text("Seller share 70%: JOD " + Money(p.JodAmount)).Bold();
                c.Item().Text("Amount received: " + Money(p.Amount) + " " + p.Currency).Bold().FontSize(18).FontColor("#137958");
                c.Item().Text("PayPal batch: " + p.BatchId).FontSize(9);
                c.Item().Text("PayPal item: " + p.ItemId).FontSize(9);
                c.Item().Text("Status: SUCCESS · Environment: " + p.Environment);
                c.Item().Text("This confirms the seller earnings transfer. AI subscriptions are excluded. Provider fees are borne separately by the platform.").FontSize(9);
            });
            page.Footer().AlignCenter().Text("StockMind · Payment confirmation, not a product purchase invoice.").FontSize(9);
        })).GeneratePdf();
    }
}
