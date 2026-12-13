using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Rpms.Web.Controllers;

public class AssetsController : Controller
{
    private readonly AppDbContext _db;
    private readonly ActivityLog _log;
    private readonly WorkflowService _flow;
    public AssetsController(AppDbContext db, ActivityLog log, WorkflowService flow) { _db = db; _log = log; _flow = flow; }

    public async Task<IActionResult> Index(int? m, AssetKind? k, string? q)
    {
        ViewData["Title"] = "أصول الطريق";
        ViewData["Nav"] = "assets";
        var assets = await _db.Assets.AsNoTracking().Include(a => a.Element).ThenInclude(e => e!.Municipality).ToListAsync();
        if (m is int mid) assets = assets.Where(a => a.Element?.MunicipalityId == mid).ToList();
        if (k is AssetKind kind) assets = assets.Where(a => a.Kind == kind).ToList();
        if (!string.IsNullOrWhiteSpace(q))
            assets = assets.Where(a => ArabicText.Contains(a.Code, q) || ArabicText.Contains(a.Name, q) || ArabicText.Contains(a.Element?.Code, q)).ToList();
        ViewBag.Munis = await _db.Municipalities.AsNoTracking().OrderBy(x => x.Name).ToListAsync();
        ViewBag.Elements = await _db.Elements.AsNoTracking().OrderBy(e => e.Code).ToListAsync();
        ViewBag.M = m; ViewBag.K = k; ViewBag.Q = q;
        var intersections = await _db.Elements.AsNoTracking().Include(e => e.Municipality).Where(e => e.Kind == ElementKind.Intersection).ToListAsync();
        var covered = assets.Where(a => a.Element?.Kind == ElementKind.Intersection && a.LastInspectionAt != null && a.LastInspectionAt.Value.Date.AddDays(a.IntervalDays) >= Clock.Today)
            .Select(a => a.ElementId).ToHashSet();
        ViewBag.IntersectionTotal = intersections.Count;
        ViewBag.IntersectionCovered = intersections.Count(e => covered.Contains(e.Id));
        ViewBag.ByMuni = intersections.GroupBy(e => e.Municipality?.Name ?? "—").Select(g => new
        {
            Name = g.Key,
            Total = g.Count(),
            Covered = g.Count(e => covered.Contains(e.Id))
        }).OrderBy(x => x.Name).ToList();
        return View(assets.OrderBy(a => a.Code).ToList());
    }

    [HttpPost]
    [Authorize(Policy = "Engineer")]
    public async Task<IActionResult> Create(int elementId, AssetKind kind, string code, string name, AssetState condition, int intervalDays)
    {
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name))
        { TempData["Err"] = "رمز الأصل واسمه مطلوبان."; return RedirectToAction(nameof(Index)); }
        var asset = new RoadAsset
        {
            ElementId = elementId,
            Kind = kind,
            Code = code.Trim().ToUpperInvariant(),
            Name = name.Trim(),
            Condition = condition,
            IntervalDays = intervalDays <= 0 ? 180 : intervalDays,
            LastInspectionAt = Clock.Now
        };
        _db.Assets.Add(asset);
        _db.AssetChecks.Add(new AssetCheck { Asset = asset, At = Clock.Now, Previous = condition, Current = condition, Notes = "تسجيل الأصل", UserId = User.Id() });
        _log.Add(User, "إنشاء", "أصل", code, name);
        await _db.SaveChangesAsync();
        TempData["Ok"] = "سُجّل الأصل.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [Authorize(Policy = "Inspect")]
    public async Task<IActionResult> Inspect(int id, AssetState condition, string? notes)
    {
        var asset = await _db.Assets.FirstOrDefaultAsync(a => a.Id == id);
        if (asset is null) return NotFound();
        var previous = asset.Condition;
        asset.Condition = condition;
        asset.LastInspectionAt = Clock.Now;
        _db.AssetChecks.Add(new AssetCheck { AssetId = id, At = Clock.Now, Previous = previous, Current = condition, Notes = notes ?? "تحديث الحالة", UserId = User.Id() });
        _log.Add(User, "فحص", "أصل", asset.Code, Labels.AssetStateName(previous) + " → " + Labels.AssetStateName(condition));
        await _db.SaveChangesAsync();
        TempData["Ok"] = "سُجّل فحص الأصل.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [Authorize(Policy = "Engineer")]
    public async Task<IActionResult> WorkOrder(int id)
    {
        var asset = await _db.Assets.Include(a => a.Element).FirstOrDefaultAsync(a => a.Id == id);
        if (asset?.Element is null) return NotFound();
        var order = await _flow.OpenOrder(asset.Element, OrderSource.Asset, asset.Id, TreatKind.Patching, "صيانة أصل " + asset.Name, asset.Element.AreaM2, "", null, Clock.Today.AddDays(14), User.Id(), asset.Code);
        _log.Add(User, "أمر صيانة", "أصل", asset.Code, order.Number);
        await _db.SaveChangesAsync();
        TempData["Ok"] = "أُنشئ الأمر " + order.Number;
        return RedirectToAction("Details", "WorkOrders", new { id = order.Id });
    }
}
