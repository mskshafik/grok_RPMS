using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Rpms.Web.Controllers;

public class HomeController : Controller
{
    private readonly AppDbContext _db;
    private readonly KpiService _kpi;
    public HomeController(AppDbContext db, KpiService kpi) { _db = db; _kpi = kpi; }

    public async Task<IActionResult> Index(int? m, int? s, ElementKind? k, OpStatus? o)
    {
        ViewData["Title"] = "لوحة المؤشرات";
        ViewData["Nav"] = "dash";
        await Filters();
        ViewBag.M = m; ViewBag.S = s; ViewBag.K = k; ViewBag.O = o;
        return View(await _kpi.Build(m, s, k, o));
    }

    [HttpGet("/search")]
    public async Task<IActionResult> Search(string? q)
    {
        if (string.IsNullOrWhiteSpace(q)) return Json(Array.Empty<SearchHit>());
        var elements = await ElementFilters.Page(_db, new ElementQuery { Q = q, P = 1 }, 8);
        var hits = elements.Items.Select(e => new SearchHit
        {
            Title = e.Code + " — " + e.Name,
            Meta = Labels.Kind(e.Kind) + " · " + (e.Municipality?.Name ?? ""),
            Url = "/Elements/Details/" + e.Id
        }).ToList();
        var complaints = await _db.Complaints.AsNoTracking().Where(c => c.Number.Contains(q) || c.Title.Contains(q)).Take(4).ToListAsync();
        hits.AddRange(complaints.Select(c => new SearchHit { Title = c.Number + " — " + c.Title, Meta = "بلاغ", Url = "/Complaints?q=" + Uri.EscapeDataString(c.Number) }));
        var orders = await _db.WorkOrders.AsNoTracking().Where(o => o.Number.Contains(q) || o.Title.Contains(q)).Take(4).ToListAsync();
        hits.AddRange(orders.Select(o => new SearchHit { Title = o.Number + " — " + o.Title, Meta = "أمر صيانة", Url = "/WorkOrders/Details/" + o.Id }));
        return Json(hits.Take(12));
    }

    [AllowAnonymous]
    public IActionResult Error()
    {
        ViewData["Title"] = "خطأ";
        return View();
    }

    private async Task Filters()
    {
        ViewBag.Munis = await _db.Municipalities.AsNoTracking().OrderBy(m => m.Name).ToListAsync();
        ViewBag.Sectors = await _db.Sectors.AsNoTracking().OrderBy(s => s.Name).ToListAsync();
    }
}
