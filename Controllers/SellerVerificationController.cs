using Microsoft.AspNetCore.Mvc;

namespace StockMind.Controllers;

// Preserve old bookmarks while keeping registration documents outside the signed-in website.
public sealed class SellerVerificationController : Controller
{
    [HttpGet]
    public IActionResult Index() => RedirectToAction("SellerApplication", "Account");
    [HttpPost]
    public IActionResult Submit() => RedirectToAction("SellerApplication", "Account");
    [HttpGet]
    public IActionResult Document(long id) => RedirectToAction("ApplicationDocument", "Account", new { id });
}
