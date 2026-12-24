using System.Security.Cryptography;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using StockMind.Data;
using StockMind.Models;
using StockMind.Services;

namespace StockMind.Controllers;

[Authorize, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class DeliveryController(StockMindDb db, DeliveryCryptography crypto, IDeliveryEmailSender email,
    DeliveryReceiptPdf pdf) : StockController
{
    private const string GenericError = "Could not complete this step. Check the code or request a new one.";
    private string Ip => HttpContext.Connection.RemoteIpAddress?.ToString() ?? "";
    private string Agent => Request.Headers.UserAgent.ToString()[..Math.Min(512, Request.Headers.UserAgent.ToString().Length)];
    private string ActorRole => User.FindFirstValue(ClaimTypes.Role) ?? "";
    private string TokenKey(long id) => $"delivery-sign:{id}";
    private void Audit(long id, string action, object? details = null) => db.DeliveryAuditLogs.Add(new() {
        ReceiptId = id, Action = action, ActorUserId = UserId, ActorRole = ActorRole, Ip = Ip, UserAgent = Agent,
        DetailsJson = JsonSerializer.Serialize(details ?? new {}), CreatedAtUtc = DateTime.UtcNow });
    private IActionResult Back(long orderId, string? message = null) {
        if (message is not null) TempData["DeliveryMessage"] = message;
        var popup = Request.HasFormContentType && Request.Form["popup"] == "true";
        return RedirectToAction(nameof(Confirm), new { orderId, popup = popup ? "true" : null });
    }
    private IQueryable<Models.Database.Order> OwnOrder(long id) => db.Orders.Where(o => o.OrderId == id && o.BuyerId == UserId);
    private static bool Eligible(string status) => status is "delivered" or "shipped" or "out_for_delivery";
    private async Task<DeliveryReceipt?> Receipt(long orderId, CancellationToken ct)
    {
        var order = await OwnOrder(orderId).Select(o => new {o.OrderId,o.OrderStatus}).SingleOrDefaultAsync(ct);
        if (order is null || !Eligible(order.OrderStatus)) return null;
        var receipt = await db.DeliveryReceipts.SingleOrDefaultAsync(r => r.OrderId == orderId && r.BuyerId == UserId,ct);
        if (receipt is not null) return receipt;
        var sellers = await db.OrderItems.Where(i => i.OrderId == orderId).Select(i => i.SellerId).Distinct().ToListAsync(ct);
        receipt = new() { OrderId = orderId, BuyerId = UserId, SellerId = sellers.Count == 1 ? sellers[0] : null,
            CreatedAtUtc = DateTime.UtcNow, VerificationCode = DeliveryCryptography.RandomId() };
        db.DeliveryReceipts.Add(receipt); await db.SaveChangesAsync(ct);
        Audit(receipt.Id,"Created"); await db.SaveChangesAsync(ct); return receipt;
    }
    [Authorize(Roles="buyer,seller"), HttpGet]
    public async Task<IActionResult> Confirm(long orderId, bool popup, CancellationToken ct)
    {
        ViewData["Popup"] = popup;
        await using var transaction = await Commerce.Lock(db);
        var receipt = await Receipt(orderId,ct);
        if (receipt is null) return NotFound();
        await transaction.CommitAsync(ct);
        var orderNumber = await OwnOrder(orderId).Select(o=>o.OrderNumber).SingleAsync(ct);
        ViewData["Cancelled"]=await db.DeliveryAuditLogs.AnyAsync(a=>a.ReceiptId==receipt.Id&&a.Action=="Cancelled",ct);
        var lines = await Lines(orderId,null,ct);
        var token = HttpContext.Session.GetString(TokenKey(receipt.Id));
        var canDraw = token is not null && await db.DeliveryOtps.AnyAsync(o=> o.ReceiptId==receipt.Id && o.UserId==UserId
            && o.TokenHash==DeliveryCryptography.HashText(token) && o.SessionHash==DeliveryCryptography.HashText(HttpContext.Session.Id)
            && o.TokenUsedAtUtc==null && o.TokenExpiresAtUtc>DateTime.UtcNow,ct);
        var masked = await db.DeliveryOtps.Where(o=>o.ReceiptId==receipt.Id).OrderByDescending(o=>o.Id).Select(o=>o.MaskedTarget).FirstOrDefaultAsync(ct);
        var lastOtp=await db.DeliveryOtps.Where(o=>o.ReceiptId==receipt.Id).OrderByDescending(o=>o.Id)
            .Select(o=>new{o.CreatedAtUtc,o.ExpiresAtUtc}).FirstOrDefaultAsync(ct);
        ViewData["ResendAt"]=lastOtp is null?null:DateTime.SpecifyKind(lastOtp.CreatedAtUtc.AddSeconds(60),DateTimeKind.Utc);
        ViewData["CodeExpiry"]=lastOtp is null?null:DateTime.SpecifyKind(lastOtp.ExpiresAtUtc,DateTimeKind.Utc);
        return View(new DeliveryPage(receipt,orderNumber,lines,crypto.Ready,canDraw,masked,[],
            await db.DeliveryIssues.Where(i=>i.ReceiptId==receipt.Id).ToListAsync(ct),
            await db.DeliveryTicketMessages.Where(m=>m.ActorRole!="seller" && m.VisibleToSellerId==null
                && db.DeliveryIssues.Any(i=>i.Id==m.IssueId && i.ReceiptId==receipt.Id)).OrderBy(m=>m.Id).ToListAsync(ct)));
    }
    [Authorize(Roles="buyer,seller"), HttpPost, EnableRateLimiting("delivery")]
    public async Task<IActionResult> SendOtp(long orderId, CancellationToken ct)
    {
        if (!crypto.Ready) return Back(orderId,"Delivery signing is not configured yet.");
        await using var transaction = await Commerce.Lock(db);
        var receipt = await Receipt(orderId,ct);
        if (receipt is null) return NotFound();
        if (receipt.Status is "Signed" or "Disputed" or "Cancelled") return Back(orderId);
        var now=DateTime.UtcNow;
        var recent = db.DeliveryOtps.Where(o=>o.CreatedAtUtc>now.AddHours(-1));
        if (await recent.CountAsync(o=>o.UserId==UserId || o.Ip==Ip,ct)>=5
            || await recent.AnyAsync(o=>o.UserId==UserId && o.ReceiptId==receipt.Id && o.CreatedAtUtc>now.AddSeconds(-60),ct))
            return Back(orderId,"Please wait before requesting another code.");
        var address=await db.Users.Where(u=>u.UserId==UserId).Select(u=>u.Email).SingleAsync(ct);
        var old=await db.DeliveryOtps.Where(o=>o.ReceiptId==receipt.Id && o.TokenUsedAtUtc==null).ToListAsync(ct);
        foreach(var previous in old) { previous.ConsumedAtUtc ??= now; previous.TokenUsedAtUtc=now; }
        HttpContext.Session.Remove(TokenKey(receipt.Id));
        var code=RandomNumberGenerator.GetInt32(0,1_000_000).ToString("D6");
        var salt=RandomNumberGenerator.GetBytes(32);
        var at=address.IndexOf('@');
        var otp=new DeliveryOtp { ReceiptId=receipt.Id,UserId=UserId,Salt=salt,CodeHash=crypto.OtpHash(code,salt,receipt.Id,UserId),
            CreatedAtUtc=now,ExpiresAtUtc=now.AddMinutes(10),Ip=Ip,MaskedTarget=at>0?address[..1]+"***"+address[at..]:"***" };
        db.DeliveryOtps.Add(otp);receipt.Status="OtpSent";Audit(receipt.Id,"OtpRequested");
        await db.SaveChangesAsync(ct);await transaction.CommitAsync(ct);
        try {
            await email.SendDeliveryAsync(address,"StockMind delivery confirmation | تأكيد الاستلام",
                $"Your delivery confirmation code is {code}. It expires in 10 minutes. Do not share it.\nرمز تأكيد استلام طلبك هو {code}. صالح لمدة 10 دقائق.",ct);
        } catch (Exception ex) when (ex is System.Net.Mail.SmtpException or InvalidOperationException or OperationCanceledException) {
            otp.ConsumedAtUtc=DateTime.UtcNow;Audit(receipt.Id,"OtpDeliveryFailed");
            await db.SaveChangesAsync(CancellationToken.None);
            return Back(orderId,"Email delivery is unavailable. Please try again later.");
        }
        return Back(orderId,"A verification code was sent to your registered email.");
    }
    [Authorize(Roles="buyer,seller"), HttpPost, EnableRateLimiting("delivery")]
    public async Task<IActionResult> VerifyOtp(long orderId,string code,CancellationToken ct)
    {
        await using var transaction=await Commerce.Lock(db);
        var receipt=await db.DeliveryReceipts.SingleOrDefaultAsync(r=>r.OrderId==orderId && r.BuyerId==UserId,ct);
        if(receipt is null || !await OwnOrder(orderId).AnyAsync(ct))return NotFound();
        if(receipt.Status is "Signed" or "Disputed" or "Cancelled")return Back(orderId);
        var otp=await db.DeliveryOtps.Where(o=>o.ReceiptId==receipt.Id && o.UserId==UserId).OrderByDescending(o=>o.Id).FirstOrDefaultAsync(ct);
        var now=DateTime.UtcNow;
        if(otp is null || !DeliveryCryptography.OtpUsable(otp,now))return Back(orderId,GenericError);
        var matches=code is not null && code.Length==6 && !code.Any(c=>c<'0'||c>'9') && crypto.OtpMatches(otp,code,now);
        otp.Attempts++;
        if(!matches){
            Audit(receipt.Id,"OtpRejected");await db.SaveChangesAsync(ct);await transaction.CommitAsync(ct);return Back(orderId,GenericError);
        }
        otp.ConsumedAtUtc=now;
        var token=DeliveryCryptography.RandomId();HttpContext.Session.SetString(TokenKey(receipt.Id),token);
        otp.TokenHash=DeliveryCryptography.HashText(token);otp.SessionHash=DeliveryCryptography.HashText(HttpContext.Session.Id);
        otp.TokenExpiresAtUtc=now.AddMinutes(10);
        Audit(receipt.Id,"OtpVerified");await db.SaveChangesAsync(ct);await transaction.CommitAsync(ct);return Back(orderId);
    }
    [Authorize(Roles="buyer,seller"), HttpPost, RequestSizeLimit(300000), EnableRateLimiting("delivery")]
    public async Task<IActionResult> Sign(long orderId,string signatureImage,bool received,decimal? latitude,decimal? longitude,CancellationToken ct)
    {
        await using var transaction=await Commerce.Lock(db);
        var receipt=await db.DeliveryReceipts.SingleOrDefaultAsync(r=>r.OrderId==orderId && r.BuyerId==UserId,ct);
        var order=await OwnOrder(orderId).Include(o=>o.OrderItems).Include(o=>o.Shipments).SingleOrDefaultAsync(ct);
        if(receipt is null || order is null)return NotFound();
        if(receipt.Status=="Signed")return Back(orderId);
        var token=HttpContext.Session.GetString(TokenKey(receipt.Id));
        var now=DateTime.UtcNow;
        var hash=token is null?"":DeliveryCryptography.HashText(token);
        var otp=await db.DeliveryOtps.SingleOrDefaultAsync(o=>o.ReceiptId==receipt.Id && o.UserId==UserId && o.TokenHash==hash
            && o.SessionHash==DeliveryCryptography.HashText(HttpContext.Session.Id) && o.TokenUsedAtUtc==null && o.TokenExpiresAtUtc>now,ct);
        if(!ModelState.IsValid || !received || !crypto.Ready || otp is null || !Eligible(order.OrderStatus)
            || receipt.Status is "Disputed" or "Cancelled")return Back(orderId,GenericError);
        if(latitude is < -90 or >90 || longitude is < -180 or >180 || latitude.HasValue!=longitude.HasValue)return BadRequest();
        latitude=latitude.HasValue?decimal.Round(latitude.Value,7):null;longitude=longitude.HasValue?decimal.Round(longitude.Value,7):null;
        byte[] image;try{image=DeliveryCryptography.CleanPng(signatureImage??"");}
        catch(ArgumentException){return Back(orderId,"Draw a valid signature before confirming.");}
        var lines=order.OrderItems.OrderBy(i=>i.OrderItemId).Select(i=>new DeliveryLine(i.OrderItemId,i.SellerId,
            i.ProductNameSnapshot,i.Quantity,i.UnitsPerLot,i.UnitPrice,i.LineTotal)).ToArray();
        receipt.DocumentJson=DeliveryCryptography.Canonical(new DeliveryDocument(1,receipt.Id,orderId,order.OrderNumber,UserId,
            lines.Select(i=>i.SellerId).Distinct().Order().ToArray(),lines,receipt.VerificationCode,now,Ip,Agent,latitude,longitude,
            "I received all items in good condition."));
        var evidenceHash=DeliveryCryptography.EvidenceHash(receipt.DocumentJson,image);
        receipt.DocumentHash=Convert.ToHexString(evidenceHash);receipt.ServerSignature=crypto.SignHash(evidenceHash);
        receipt.SigningKeyId=crypto.KeyId;receipt.SignatureImage=crypto.Encrypt(image);receipt.SignedAtUtc=now;
        receipt.IpAddress=Ip;receipt.UserAgent=Agent;receipt.GeoLat=latitude;receipt.GeoLng=longitude;
        receipt.Flagged=latitude.HasValue;receipt.Status="Signed";
        order.OrderStatus="delivered";
        foreach(var shipment in order.Shipments){shipment.ShipmentStatus="delivered";shipment.DeliveredAt??=now;}
        otp.TokenUsedAtUtc=now;Audit(receipt.Id,"Signed");
        var admins=await db.Users.Where(u=>u.Role.RoleName=="admin" && u.AccountStatus=="active").Select(u=>u.UserId).ToListAsync(ct);
        foreach(var admin in admins)db.Notifications.Add(new(){UserId=admin,Title="Delivery receipt signed",
            Body=$"Delivery receipt {receipt.Id} is ready for review.",NotificationType="delivery-receipt"});
        var sellerIds=lines.Select(i=>i.SellerId).Distinct().ToArray();
        var sellers=await db.SellerProfiles.Where(s=>sellerIds.Contains(s.SellerId)).Select(s=>s.UserId).ToListAsync(ct);
        foreach(var seller in sellers)db.Notifications.Add(new(){UserId=seller,Title="Delivery verified",Body=$"Order {order.OrderNumber} · Delivery verified",NotificationType="seller-delivery"});
        db.DeliveryEmails.Add(new(){ReceiptId=receipt.Id,UserId=UserId,CreatedAtUtc=now});
        await db.SaveChangesAsync(ct);await transaction.CommitAsync(ct);
        HttpContext.Session.Remove(TokenKey(receipt.Id));return Back(orderId);
    }
    [Authorize(Roles="buyer,seller"),HttpPost,EnableRateLimiting("delivery")]
    public async Task<IActionResult> ReportIssue(long orderId,string message,CancellationToken ct)
    {
        if(string.IsNullOrWhiteSpace(message)||message.Trim().Length>2000)return BadRequest();
        await using var transaction=await Commerce.Lock(db);
        var receipt=await Receipt(orderId,ct);if(receipt is null)return NotFound();
        var issue=await db.DeliveryIssues.FirstOrDefaultAsync(i=>i.ReceiptId==receipt.Id && i.Status=="Open",ct);
        if(issue is null){issue=new(){ReceiptId=receipt.Id,BuyerId=UserId,CreatedAtUtc=DateTime.UtcNow};db.DeliveryIssues.Add(issue);await db.SaveChangesAsync(ct);}
        db.DeliveryTicketMessages.Add(new(){IssueId=issue.Id,ActorUserId=UserId,ActorRole="buyer",Message=message.Trim(),CreatedAtUtc=DateTime.UtcNow});
        if(receipt.Status!="Signed")receipt.Status="Disputed";
        var tokens=await db.DeliveryOtps.Where(o=>o.ReceiptId==receipt.Id&&o.TokenUsedAtUtc==null).ToListAsync(ct);
        foreach(var token in tokens){token.TokenUsedAtUtc=DateTime.UtcNow;token.ConsumedAtUtc??=DateTime.UtcNow;}
        HttpContext.Session.Remove(TokenKey(receipt.Id));
        Audit(receipt.Id,"IssueOpened",new{issueId=issue.Id});
        var admins=await db.Users.Where(u=>u.Role.RoleName=="admin" && u.AccountStatus=="active").Select(u=>u.UserId).ToListAsync(ct);
        foreach(var id in admins)db.Notifications.Add(new(){UserId=id,Title="Delivery issue",Body=$"Delivery receipt {receipt.Id} needs review.",NotificationType="delivery-receipt"});
        await db.SaveChangesAsync(ct);await transaction.CommitAsync(ct);return Back(orderId);
    }
    [Authorize(Roles="admin"),HttpGet]
    public async Task<IActionResult> Admin(string? status,long? orderId,DateTime? from,DateTime? to,bool flagged=false,CancellationToken ct=default)
    {
        var rows=db.DeliveryReceipts.AsNoTracking();
        if(status is not null)rows=rows.Where(r=>r.Status==status);
        if(orderId.HasValue)rows=rows.Where(r=>r.OrderId==orderId);
        if(from.HasValue)rows=rows.Where(r=>r.CreatedAtUtc>=from);
        if(to.HasValue)rows=rows.Where(r=>r.CreatedAtUtc<to.Value.AddDays(1));
        if(flagged)rows=rows.Where(r=>r.Flagged);
        return View(await rows.OrderByDescending(r=>r.Id).Take(100).ToListAsync(ct));
    }
    [Authorize(Roles="admin"),HttpGet]
    public async Task<IActionResult> Evidence(long id,CancellationToken ct)
    {
        var r=await db.DeliveryReceipts.AsNoTracking().SingleOrDefaultAsync(r=>r.Id==id,ct);if(r is null)return NotFound();
        Audit(id,"EvidenceViewed");await db.SaveChangesAsync(ct);
        var number=await db.Orders.Where(o=>o.OrderId==r.OrderId).Select(o=>o.OrderNumber).SingleAsync(ct);
        return View(new DeliveryPage(r,number,await Lines(r.OrderId,null,ct),false,false,null,
            await db.DeliveryAuditLogs.Where(a=>a.ReceiptId==id).OrderBy(a=>a.Id).ToListAsync(ct),
            await db.DeliveryIssues.Where(i=>i.ReceiptId==id).ToListAsync(ct),
            await db.DeliveryTicketMessages.Where(m=>db.DeliveryIssues.Any(i=>i.Id==m.IssueId && i.ReceiptId==id)).OrderBy(m=>m.Id).ToListAsync(ct)));
    }
    [Authorize(Roles="admin"),HttpPost,EnableRateLimiting("delivery")]
    public async Task<IActionResult> Integrity(long id,CancellationToken ct)
    {
        var r=await db.DeliveryReceipts.AsNoTracking().SingleOrDefaultAsync(r=>r.Id==id,ct);if(r is null)return NotFound();
        var valid=crypto.Verify(r);Audit(id,"IntegrityChecked",new{valid});await db.SaveChangesAsync(ct);
        TempData["Integrity"]=valid?"VALID":"TAMPERED";return RedirectToAction(nameof(Evidence),new{id});
    }
    [Authorize(Roles="admin"),HttpPost]
    public async Task<IActionResult> Reply(long issueId,string message,long? sellerId,bool close=false,CancellationToken ct=default)
    {
        if(string.IsNullOrWhiteSpace(message)||message.Trim().Length>2000)return BadRequest();
        var issue=await db.DeliveryIssues.SingleOrDefaultAsync(i=>i.Id==issueId,ct);if(issue is null)return NotFound();
        var r=await db.DeliveryReceipts.SingleAsync(r=>r.Id==issue.ReceiptId,ct);
        if(sellerId.HasValue && !await db.OrderItems.AnyAsync(i=>i.OrderId==r.OrderId && i.SellerId==sellerId,ct))return NotFound();
        db.DeliveryTicketMessages.Add(new(){IssueId=issueId,ActorUserId=UserId,ActorRole="admin",Message=message.Trim(),
            VisibleToSellerId=sellerId,CreatedAtUtc=DateTime.UtcNow});
        if(close){issue.Status="Closed";if(r.Status=="Disputed")r.Status="Pending";}
        Audit(r.Id,"AdminReply",new{issueId,sellerId,close});await db.SaveChangesAsync(ct);
        return RedirectToAction(nameof(Evidence),new{id=r.Id});
    }
    [Authorize(Roles="seller"),HttpPost]
    public async Task<IActionResult> SellerReply(long issueId,string message,CancellationToken ct)
    {
        if(string.IsNullOrWhiteSpace(message)||message.Trim().Length>2000)return BadRequest();
        var seller=await db.SellerProfiles.Where(s=>s.UserId==UserId).Select(s=>(long?)s.SellerId).SingleOrDefaultAsync(ct);
        var issue=await db.DeliveryIssues.SingleOrDefaultAsync(i=>i.Id==issueId && i.Status=="Open"
            && db.DeliveryTicketMessages.Any(m=>m.IssueId==i.Id && m.ActorRole=="admin" && m.VisibleToSellerId==seller),ct);
        if(issue is null||seller is null)return NotFound();
        var r=await db.DeliveryReceipts.SingleAsync(r=>r.Id==issue.ReceiptId,ct);
        if(!await db.OrderItems.AnyAsync(i=>i.OrderId==r.OrderId && i.SellerId==seller,ct))return NotFound();
        db.DeliveryTicketMessages.Add(new(){IssueId=issueId,ActorUserId=UserId,ActorRole="seller",VisibleToSellerId=seller,Message=message.Trim(),CreatedAtUtc=DateTime.UtcNow});
        Audit(r.Id,"SellerReply",new{issueId});await db.SaveChangesAsync(ct);return RedirectToAction(nameof(SellerProof),new{orderId=r.OrderId});
    }
    [Authorize(Roles="seller"),HttpGet]
    public async Task<IActionResult> SellerProof(long orderId,bool download=false,CancellationToken ct=default)
    {
        var seller=await db.SellerProfiles.Where(s=>s.UserId==UserId).Select(s=>(long?)s.SellerId).SingleOrDefaultAsync(ct);
        if(seller is null||!await db.OrderItems.AnyAsync(i=>i.OrderId==orderId&&i.SellerId==seller,ct))return NotFound();
        var receipt=await db.DeliveryReceipts.AsNoTracking().Where(r=>r.OrderId==orderId)
            .Select(r=>new{r.Id,Status=db.DeliveryAuditLogs.Any(a=>a.ReceiptId==r.Id&&a.Action=="Cancelled")?"Cancelled":r.Status,r.SignedAtUtc,r.VerificationCode}).SingleOrDefaultAsync(ct);
        var number=await db.Orders.Where(o=>o.OrderId==orderId).Select(o=>o.OrderNumber).SingleAsync(ct);
        var lines=await Lines(orderId,seller,ct);
        if(download && receipt?.Status=="Signed")return File(pdf.Redacted(number,lines,receipt.SignedAtUtc,receipt.VerificationCode),"application/pdf","delivery-proof.pdf");
        var safeReceipt=new DeliveryReceipt{OrderId=orderId,Status=receipt?.Status??"Pending",SignedAtUtc=receipt?.SignedAtUtc,VerificationCode=receipt?.Status=="Signed"?receipt.VerificationCode:""};
        var messages=receipt is null?[]:await db.DeliveryTicketMessages.AsNoTracking()
            .Where(m=>m.VisibleToSellerId==seller && m.ActorRole!="buyer" && db.DeliveryIssues.Any(i=>i.Id==m.IssueId&&i.ReceiptId==receipt.Id)).OrderBy(m=>m.Id).ToListAsync(ct);
        return View(new DeliveryPage(safeReceipt,number,lines,false,false,null,[],[],messages));
    }
    [Authorize(Roles="buyer,seller,admin"),HttpGet]
    public async Task<IActionResult> Signature(long id,CancellationToken ct)
    {
        var r=await db.DeliveryReceipts.AsNoTracking().SingleOrDefaultAsync(r=>r.Id==id
            && (User.IsInRole("admin")||r.BuyerId==UserId),ct);
        if(r?.SignatureImage is null||!crypto.Verify(r))return NotFound();
        Audit(id,"SignatureViewed");await db.SaveChangesAsync(ct);
        return File(crypto.Decrypt(r.SignatureImage),"image/png");
    }
    [Authorize(Roles="buyer,seller,admin"),HttpGet]
    public async Task<IActionResult> Download(long id,CancellationToken ct)
    {
        var r=await db.DeliveryReceipts.AsNoTracking().SingleOrDefaultAsync(r=>r.Id==id
            && (User.IsInRole("admin")||r.BuyerId==UserId),ct);
        if(r is null||!crypto.Verify(r))return NotFound();
        Audit(id,"PdfDownloaded");await db.SaveChangesAsync(ct);
        return File(pdf.Full(r,crypto.Decrypt(r.SignatureImage!)),"application/pdf","delivery-receipt.pdf");
    }
    [AllowAnonymous,HttpGet("/Verify/{code}"),EnableRateLimiting("delivery-public")]
    public async Task<IActionResult> Verify(string code,CancellationToken ct)
    {
        var r=code.Length==48?await db.DeliveryReceipts.AsNoTracking().SingleOrDefaultAsync(r=>r.VerificationCode==code,ct):null;
        var valid=r is not null && crypto.Verify(r) && !await db.DeliveryAuditLogs.AnyAsync(a=>a.ReceiptId==r.Id&&a.Action=="Cancelled",ct);
        ViewBag.Valid=valid;ViewBag.Time=valid?r!.SignedAtUtc:null;
        ViewBag.Order=valid?$"***{r!.OrderId % 1000:D3}":null;return View();
    }
    [Authorize(Roles="admin"),HttpPost]
    public async Task<IActionResult> Cancel(long id,string reason,CancellationToken ct)
    {
        if(string.IsNullOrWhiteSpace(reason)||reason.Length>1000)return BadRequest();
        var r=await db.DeliveryReceipts.SingleOrDefaultAsync(r=>r.Id==id,ct);if(r is null)return NotFound();
        if(r.Status!="Signed")r.Status="Cancelled";
        Audit(id,"Cancelled",new{reason=reason.Trim()});await db.SaveChangesAsync(ct);
        return RedirectToAction(nameof(Evidence),new{id});
    }
    private Task<List<DeliveryLine>> Lines(long orderId,long? seller,CancellationToken ct)=>
        db.OrderItems.AsNoTracking().Where(i=>i.OrderId==orderId && (seller==null||i.SellerId==seller)).OrderBy(i=>i.OrderItemId)
            .Select(i=>new DeliveryLine(i.OrderItemId,i.SellerId,i.ProductNameSnapshot,i.Quantity,i.UnitsPerLot,i.UnitPrice,i.LineTotal)).ToListAsync(ct);
}
