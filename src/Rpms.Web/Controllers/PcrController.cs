using Microsoft.AspNetCore.Mvc;

namespace Rpms.Web.Controllers;

public class PcrController : Controller
{
    private readonly AppDbContext _db;
    public PcrController(AppDbContext db) => _db = db;

    public async Task<IActionResult> Index(int? m)
    {
        ViewData["Title"] = "المؤشرات المركّبة PCR";
        ViewData["Nav"] = "pcr";
        var snaps = await _db.PcrSnapshots.AsNoTracking().Include(p => p.Element).ThenInclude(e => e!.Municipality).OrderByDescending(p => p.ComputedAt).ToListAsync();
        if (m is int mid) snaps = snaps.Where(p => p.Element?.MunicipalityId == mid).ToList();
        ViewBag.Munis = await _db.Municipalities.AsNoTracking().OrderBy(x => x.Name).ToListAsync();
        ViewBag.M = m;
        ViewBag.Accepted = await _db.Batches.CountAsync(b => b.Status == BatchStatus.Accepted);
        return View(snaps);
    }
}
