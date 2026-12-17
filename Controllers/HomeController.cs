using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StockMind.Data;
using StockMind.Models;
using StockMind.Models.Database;

namespace StockMind.Controllers;

public sealed class HomeController(StockMindDb db) : StockController
{
    [HttpGet("/"), HttpGet("/Home/Index"), HttpGet("/home/index.html")]
    public async Task<IActionResult> Index()
    {
        if (Request.Path != "/home/index.html")
            return LocalRedirect(Url.Content("~/home/index.html"));

        var available = Commerce.Available(db).Where(l => l.ListingQuantity > 0);
        var counts = await available.GroupBy(l => l.Product.CategoryId)
            .Select(group => new { Id = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.Id, item => item.Count);
        var categories = (await db.Categories.Where(c => c.IsActive).ToListAsync())
            .ToDictionary(c => c.CategoryName, c => new CategorySummary(c.CategoryId, c.CategoryName,
                counts.GetValueOrDefault(c.CategoryId)), StringComparer.OrdinalIgnoreCase);
        // Keep Yousef, Sarah and Mohammed on one side of the loop, and Lina and Omar
        // on the other, so new feedback never replaces one of the five opening cards.
        var feedback = await db.VwHomeFeedbacks.Where(f => f.Category == null || f.Category != SiteFeedback.OrderFeedbackCategory).OrderBy(f =>
                f.Category == "demo-electronics" ? 0 :
                f.Category == "demo-retail" ? 1 :
                f.Category == "demo-online" ? 2 :
                f.Category == "demo-business" ? 4 :
                f.Category == "demo-wholesale" ? 5 : 3)
            .ThenByDescending(f => f.SubmittedAt).ThenByDescending(f => f.FeedbackId).ToListAsync();
        feedback.AddRange(await db.SiteFeedbacks.AsNoTracking()
            .Where(f => f.ApprovalStatus == "approved" && f.Category == SiteFeedback.OrderFeedbackCategory
                && f.OrderId != null && f.Order!.OrderStatus == "delivered")
            .OrderByDescending(f => f.SubmittedAt).ThenByDescending(f => f.FeedbackId)
            .Select(f => new VwHomeFeedback
            {
                FeedbackId = f.FeedbackId, DisplayName = f.DisplayName, Category = f.Category,
                Rating = f.Rating, Message = f.Message, SubmittedAt = f.SubmittedAt
            }).ToListAsync());
        if (User.Identity?.IsAuthenticated == true)
        {
            var member = await db.Users.AsNoTracking().Where(user => user.UserId == UserId)
                .Select(user => new { name = user.FullName, email = user.Email, role = user.Role.RoleName })
                .SingleOrDefaultAsync();
            ViewData["GitHubNavbarUser"] = member;
        }

        return View("~/Views/Preview/home/index.cshtml", new LandingViewModel(categories, feedback));
    }

    [HttpGet("/Home/About"), HttpGet("/home/about.html")]
    public IActionResult About() => Request.Path.Equals("/home/about.html")
        ? PublicPage("about")
        : LocalRedirect(Url.Content("~/home/about.html"));

    [HttpGet("/Home/Policies"), HttpGet("/home/policies.html")]
    public IActionResult Policies() => PublicPage("policies");

    [HttpGet("/Home/Help"), HttpGet("/home/help.html")]
    public IActionResult Help() => PublicPage("help");

    [HttpGet("/home/contact.html")]
    public IActionResult Contact() => PublicPage("contact");

    [HttpGet("/components/navbar.html")]
    public IActionResult Navbar() => PartialView("~/Views/Preview/components/navbar.cshtml");

    [HttpGet("/components/footer.html")]
    public IActionResult Footer() => PartialView("~/Views/Preview/components/footer.cshtml");

    private ViewResult PublicPage(string page, object? model = null)
    {
        ViewData["DatabasePage"] = true;
        return View($"~/Views/Preview/home/{page}.cshtml", model);
    }

    public IActionResult Error() => View("Status", 500);
    public IActionResult Status(int code) => View(code);

    [HttpGet("/Home/Feedback"), HttpGet("/home/feedback.html")]
    public IActionResult Feedback() => PublicPage("feedback", new FeedbackForm());

    [HttpPost("/Home/Feedback"), HttpPost("/home/feedback.html")]
    public async Task<IActionResult> Feedback(FeedbackForm form)
    {
        if (!ModelState.IsValid) return PublicPage("feedback", form);
        var feedback = new StockMind.Models.Database.SiteFeedback
        {
            UserId = User.Identity?.IsAuthenticated == true ? UserId : null,
            SourceType = "site", Message = form.Message, Rating = form.Rating,
            DisplayName = form.Name, ContactEmail = form.Email, Category = form.Category, ApprovalStatus = "pending"
        };
        db.SiteFeedbacks.Add(feedback);
        await db.SaveChangesAsync();
        TempData["FeedbackReceived"] = true;
        return Redirect("/home/feedback.html");
    }

    [HttpPost("/home/contact.html"), HttpPost("/Home/Help")]
    public async Task<IActionResult> Contact(string? email, string? subject, string? message)
    {
        var signedIn = User.Identity?.IsAuthenticated == true;
        if (string.IsNullOrWhiteSpace(subject) || subject.Length > 140
            || string.IsNullOrWhiteSpace(message) || message.Trim().Length < 10 || message.Length > 2000
            || (!signedIn && (email is null || email.Length > 254 || !System.Net.Mail.MailAddress.TryCreate(email, out _))))
        {
            ModelState.AddModelError("", "Enter a valid subject, message and email.");
            return PublicPage("contact");
        }

        db.SupportTickets.Add(new() { UserId = signedIn ? UserId : null, GuestEmail = signedIn ? null : email,
            Subject = subject.Trim(), Message = message.Trim(), TicketStatus = "open" });
        await db.SaveChangesAsync();
        TempData["ContactReceived"] = true;
        return Redirect("/home/contact.html");
    }
}
