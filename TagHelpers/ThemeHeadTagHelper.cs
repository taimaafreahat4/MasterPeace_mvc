using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;

namespace StockMind;

[HtmlTargetElement("head")]
public sealed class ThemeHeadTagHelper : TagHelper
{
    [HtmlAttributeNotBound, ViewContext]
    public ViewContext ViewContext { get; set; } = null!;

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        var headContent = """
            <script>(function(){try{var m=localStorage.getItem('stockMindTheme');if(m!=='light'&&m!=='dark'&&m!=='system')m='system';var d=m==='system'?matchMedia('(prefers-color-scheme: dark)').matches:m==='dark';var r=document.documentElement;r.dataset.themeMode=m;r.dataset.theme=d?'dark':'light';r.style.colorScheme=d?'dark':'light'}catch(e){document.documentElement.dataset.themeMode='system'}})();</script>
            <link rel="stylesheet" href="/github-assets/components/language-picker.css?v=language-6" data-stockmind-language-style>
            <script src="/github-assets/components/theme.js?v=global-theme-3" defer></script>
            <script>(function(){try{var l=localStorage.getItem('stockMindLanguage')==='ar'?'ar':'en';document.documentElement.lang=l;document.documentElement.dir=l==='ar'?'rtl':'ltr'}catch(e){}})();</script>
            <script src="/github-assets/components/language.js?v=field-validation-1"></script>
            <script src="/github-assets/components/site-validation.js?v=field-validation-1"></script>
            <script src="/github-assets/customer-ai/customer-ai.js?v=22" defer></script>
            """;
        if (ViewContext.HttpContext.Items["DeliveryCspNonce"] is string nonce)
            headContent = headContent.Replace("<script>", $"<script nonce=\"{nonce}\">");
        output.PreContent.AppendHtml(headContent);
        output.PostContent.AppendHtml("""
            <link rel="stylesheet" href="/github-assets/components/stockmind-ui.css?v=store-1">
            <link rel="stylesheet" href="/github-assets/components/site-validation.css?v=field-validation-1">
            <link rel="stylesheet" href="/github-assets/components/theme.css?v=global-theme-4">
            """);
    }
}
