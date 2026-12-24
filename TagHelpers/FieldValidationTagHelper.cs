using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace StockMind;

[HtmlTargetElement("input", TagStructure = TagStructure.WithoutEndTag)]
[HtmlTargetElement("select")]
[HtmlTargetElement("textarea")]
public sealed class FieldValidationTagHelper : TagHelper
{
    [HtmlAttributeNotBound, ViewContext]
    public ViewContext ViewContext { get; set; } = null!;

    // Read the final name after the built-in MVC input helpers have generated it.
    public override int Order => int.MaxValue;

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        var name = output.Attributes["name"]?.Value?.ToString();
        if (string.IsNullOrWhiteSpace(name)) return;

        var state = ViewContext.ViewData.ModelState;
        if (!state.TryGetValue(name, out var entry))
        {
            // Some editor models are wrapped in Form or Setup on the view.
            var separator = name.IndexOf('.');
            if (separator < 0 || name[..separator] is not ("Form" or "Setup")
                || !state.TryGetValue(name[(separator + 1)..], out entry)) return;
        }
        if (entry is null || entry.Errors.Count == 0) return;

        var messages = entry.Errors.Select(error => string.IsNullOrWhiteSpace(error.ErrorMessage)
            ? "Enter a valid value." : error.ErrorMessage).Distinct();
        output.Attributes.SetAttribute("data-server-validation", string.Join(" ", messages));
        output.Attributes.SetAttribute("aria-invalid", "true");
    }
}
