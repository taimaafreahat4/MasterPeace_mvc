using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.ViewEngines;

namespace StockMind.Controllers;

public sealed class PreviewController(ICompositeViewEngine views) : Controller
{
    public IActionResult Page(string path = "")
    {
        if (!HttpContext.RequestServices.GetRequiredService<IConfiguration>().GetValue<bool>("SitePreview"))
            return NotFound();

        if (path.Length == 0)
            return LocalRedirect(Url.Content("~/home/index.html"));

        var viewPath = $"/Views/Preview/{Path.ChangeExtension(path, ".cshtml")}";
        return views.GetView(null, viewPath, isMainPage: true).Success
            ? View(viewPath)
            : NotFound();
    }
}

internal sealed class PreviewControllerFilter : IApplicationFeatureProvider<ControllerFeature>
{
    public void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature)
    {
        foreach (var controller in feature.Controllers.ToArray())
        {
            if (controller.AsType() != typeof(PreviewController))
                feature.Controllers.Remove(controller);
        }
    }
}
