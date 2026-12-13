using Microsoft.AspNetCore.Mvc;

namespace Rpms.Web.Controllers;

public class MapController : Controller
{
    private readonly AppDbContext _db;
    public MapController(AppDbContext db) => _db = db;

    public async Task<IActionResult> Index(int? m, string color = "band")
    {
        ViewData["Title"] = "الخريطة التفاعلية";
        ViewData["Nav"] = "map";
        ViewBag.Munis = await _db.Municipalities.AsNoTracking().OrderBy(x => x.Name).ToListAsync();
        ViewBag.M = m;
        ViewBag.Color = color;
        var elements = await _db.Elements.AsNoTracking()
            .Include(e => e.Municipality)
            .Include(e => e.Sector)
            .Where(e => e.GeoJson != "" && (m == null || e.MunicipalityId == m))
            .ToListAsync();
        var municipalities = await _db.Municipalities.AsNoTracking()
            .Include(x => x.Sector)
            .Where(x => m == null || x.Id == m)
            .OrderBy(x => x.Name)
            .ToListAsync();
        ViewBag.Json = MapShapes.Collection(elements, municipalities);
        return View();
    }
}
