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
            <script>(function(){var m;try{m=localStorage.getItem('stockMindTheme')}catch(e){}if(m!=='light'&&m!=='dark'&&m!=='system')m=(document.cookie.match(/(?:^|;\s*)stockMindTheme=(system|light|dark)(?:;|$)/)||[])[1]||'system';var d=m==='system'?window.matchMedia&&matchMedia('(prefers-color-scheme: dark)').matches:m==='dark';var r=document.documentElement;r.dataset.themeMode=m;r.dataset.theme=d?'dark':'light';r.style.colorScheme=d?'dark':'light'})();</script>
            <link rel="stylesheet" href="/github-assets/components/language-picker.css?v=language-6" data-stockmind-language-style>
            <script src="/github-assets/components/theme.js?v=ui-audit-1" defer></script>
            <script>(function(){try{var l=localStorage.getItem('stockMindLanguage');if(l!=='ar'&&l!=='en')l=(document.cookie.match(/(?:^|;\s*)stockMindLanguage=(ar|en)(?:;|$)/)||[])[1]||'en';document.documentElement.lang=l;document.documentElement.dir=l==='ar'?'rtl':'ltr'}catch(e){var l=(document.cookie.match(/(?:^|;\s*)stockMindLanguage=(ar|en)(?:;|$)/)||[])[1]||'en';document.documentElement.lang=l;document.documentElement.dir=l==='ar'?'rtl':'ltr'}})();</script>
            <script src="/github-assets/components/language.js?v=ui-audit-1"></script>
            <script src="/github-assets/components/site-validation.js?v=field-validation-1"></script>
            <script src="/github-assets/customer-ai/customer-ai.js?v=22" defer></script>
            """;
        if (ViewContext.HttpContext.Items["DeliveryCspNonce"] is string nonce)
            headContent = headContent.Replace("<script>", $"<script nonce=\"{nonce}\">");
        output.PreContent.AppendHtml(headContent);
        output.PostContent.AppendHtml("""
            <link rel="stylesheet" href="/github-assets/components/stockmind-ui.css?v=store-1">
            <link rel="stylesheet" href="/github-assets/components/site-validation.css?v=field-validation-1">
            <link rel="stylesheet" href="/github-assets/components/theme.css?v=ui-audit-1">
            <link rel="stylesheet" href="/css/ui-consistency.css?v=ui-audit-1">
            <link rel="stylesheet" href="/css/bundle-photo.css?v=bundle-pair-1">
            """);
    }
}
