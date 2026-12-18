using System.Text.Json;
using QRCoder;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using StockMind.Models;
namespace StockMind.Services;
public sealed class DeliveryReceiptPdf(IConfiguration configuration)
{
    private static readonly Lazy<bool> FontReady=new(()=>{
        using var stream=File.OpenRead(Path.Combine(AppContext.BaseDirectory,"App_Data","Fonts","NotoNaskhArabic-Regular.ttf"));
        QuestPDF.Drawing.FontManager.RegisterFontFromStream(stream);return true;
    });
    public byte[] Full(DeliveryReceipt r, byte[] image)
    {
        var doc=JsonSerializer.Deserialize<DeliveryDocument>(r.DocumentJson!)!;
        return Create(doc.OrderNumber,doc.Items,r.SignedAtUtc,r.VerificationCode,r.DocumentHash,image);
    }
    public byte[] Redacted(string order,IReadOnlyList<DeliveryLine> lines,DateTime? signed,string code)=>Create(order,lines,signed,code,null,null);
    private byte[] Create(string order,IReadOnlyList<DeliveryLine> lines,DateTime? signed,string code,string? hash,byte[]? image)
    {
        _=FontReady.Value;
        var origin=configuration["DeliverySignature:PublicOrigin"]?.TrimEnd('/');
        byte[]? qr=null;
        if(Uri.TryCreate(origin,UriKind.Absolute,out var uri) && (uri.Scheme=="https"||uri.IsLoopback)) {
            using var data=QRCodeGenerator.GenerateQrCode(origin+"/Verify/"+code,QRCodeGenerator.ECCLevel.Q);
            using var png=new PngByteQRCode(data);qr=png.GetGraphic(4);
        }
        return Document.Create(d=>d.Page(p=>{
            p.Size(PageSizes.A4);p.Margin(35);p.DefaultTextStyle(s=>s.FontFamily("Noto Naskh Arabic","Lato").FontSize(10).FontColor("#071735"));
            p.Header().Text("StockMind · Delivery receipt / إثبات استلام").Bold().FontSize(18);
            p.Content().PaddingTop(20).Column(c=>{
                c.Spacing(12);c.Item().Text(order);c.Item().Text($"Confirmed UTC: {signed:yyyy-MM-dd HH:mm:ss}");
                foreach(var line in lines)c.Item().Text($"{line.Product} · {line.Quantity} {(line.UnitsPerLot is int n?$"lot(s) × {n} units":"unit(s)")} · JOD {line.Total:N2}");
                c.Item().Text("Verification code: "+code).FontSize(8);
                if(image is not null)c.Item().Width(240).Height(95).Image(image).FitArea();
                if(hash is not null)c.Item().Text("SHA-256: "+hash).FontSize(8);
                if(qr is not null)c.Item().Width(90).Image(qr);
                c.Item().Text(image is null?"Seller copy · delivery status and store items only.":"Electronic proof of delivery.").FontSize(9);
            });
            p.Footer().AlignCenter().Text("StockMind").FontSize(9);
        })).GeneratePdf();
    }
}
