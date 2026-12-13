using System.Text.Encodings.Web;
using System.Text.Json;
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
        var elements = await _db.Elements.AsNoTracking().Include(e => e.Municipality)
            .Where(e => m == null || e.MunicipalityId == m).ToListAsync();
        var points = elements.Select(e => new
        {
            e.Id,
            e.Code,
            e.Name,
            kind = Labels.Kind(e.Kind),
            kindKey = e.Kind.ToString(),
            band = Labels.Band(e.Band),
            bandKey = e.Band.ToString(),
            cls = e.Class.ToString(),
            e.Lat,
            e.Lng,
            muni = e.Municipality?.Name,
            udi = e.Udi
        });
        ViewBag.Json = JsonSerializer.Serialize(points, new JsonSerializerOptions
{
    Encoder = JavaScriptEncoder.Default,
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase
});
        return View();
    }
}
