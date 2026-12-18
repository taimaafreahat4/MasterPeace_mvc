using Microsoft.AspNetCore.Razor.TagHelpers;
namespace StockMind;
[HtmlTargetElement("script")]
public sealed class DeliveryNonceTagHelper(IHttpContextAccessor accessor) : TagHelper
{
    public override void Process(TagHelperContext context,TagHelperOutput output)
    { if(accessor.HttpContext?.Items["DeliveryCspNonce"] is string nonce)output.Attributes.SetAttribute("nonce",nonce); }
}
