using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Rpms.Web.Controllers;

public class InspectionsController : Controller
{
    private readonly AppDbContext _db;
    private readonly ActivityLog _log;
    private readonly ConditionService _condition;
    public InspectionsController(AppDbContext db, ActivityLog log, ConditionService condition)
    {
        _db = db; _log = log; _condition = condition;
    }

    public async Task<IActionResult> Index(string? q)
    {
        ViewData["Title"] = "الفحوصات الميدانية";
        ViewData["Nav"] = "inspections";
        var list = await _db.Inspections.AsNoTracking().Include(i => i.Element).Include(i => i.Inspector).OrderByDescending(i => i.InspectedAt).ToListAsync();
        if (!string.IsNullOrWhiteSpace(q))
            list = list.Where(i => ArabicText.Contains(i.Element?.Code, q) || ArabicText.Contains(i.Element?.Name, q) || ArabicText.Contains(i.SampleCode, q)).ToList();
        ViewBag.Q = q;
        return View(list);
    }

    public async Task<IActionResult> Calculator(int? elementId)
    {
        ViewData["Title"] = "حاسبة PCI";
        ViewData["Nav"] = "pci";
        ViewBag.Elements = await _db.Elements.AsNoTracking().OrderBy(e => e.Code).ToListAsync();
        ViewBag.Samples = elementId is int id
            ? await _db.Samples.AsNoTracking().Where(s => s.ElementId == id).ToListAsync()
            : new List<SampleUnit>();
        ViewBag.ElementId = elementId;
        return View();
    }

    [HttpPost]
    [Authorize(Policy = "Inspect")]
    public async Task<IActionResult> Calculate(int? elementId, string? sampleCode, decimal sampleArea, bool save)
    {
        var items = new List<(int Code, string Severity, double Quantity)>();
        foreach (var def in DistressCatalog.All)
        {
            foreach (var sev in new[] { "L", "M", "H" })
            {
                var key = $"d_{def.Code}_{sev}";
                if (decimal.TryParse(Request.Form[key], System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var qty) && qty > 0)
                    items.Add((def.Code, sev, (double)qty));
            }
        }
        double area = sampleArea <= 0 ? 225 : (double)sampleArea;
        var result = PciMath.Compute(area, items);
        if (save)
        {
            if (elementId is not int eid || !await _db.Elements.AnyAsync(e => e.Id == eid))
            {
                TempData["Err"] = "اختر عنصراً قبل حفظ الفحص.";
                return RedirectToAction(nameof(Calculator));
            }
            var inspection = new Inspection
            {
                ElementId = eid,
                SampleCode = sampleCode?.Trim() ?? "",
                SampleAreaM2 = (decimal)area,
                Pci = (decimal)result.Pci,
                Band = result.Band,
                InspectedAt = Clock.Now,
                InspectorUserId = User.Id(),
                Notes = "محسوب بحاسبة PCI."
            };
            foreach (var line in result.Lines)
            {
                inspection.Distresses.Add(new Distress
                {
                    Code = line.Code,
                    Severity = line.Severity,
                    Quantity = (decimal)line.Quantity,
                    Unit = line.Unit,
                    Density = (decimal)line.Density,
                    DeductValue = (decimal)line.Deduct
                });
            }
            _db.Inspections.Add(inspection);
            await _db.SaveChangesAsync();
            await _condition.RecomputePci(eid);
            var element = await _db.Elements.FirstAsync(e => e.Id == eid);
            _log.Add(User, "فحص", "عنصر", element.Code, "PCI " + result.Pci);
            await _db.SaveChangesAsync();
            TempData["Ok"] = "حُفظ الفحص وحُدّث مؤشر المقطع المرجّح بالمساحة: " + element.Pci;
            return RedirectToAction("Details", "Elements", new { id = eid });
        }

        ViewData["Title"] = "حاسبة PCI";
        ViewData["Nav"] = "pci";
        ViewBag.Elements = await _db.Elements.AsNoTracking().OrderBy(e => e.Code).ToListAsync();
        ViewBag.Samples = elementId is int id2 ? await _db.Samples.AsNoTracking().Where(s => s.ElementId == id2).ToListAsync() : new List<SampleUnit>();
        ViewBag.ElementId = elementId;
        ViewBag.SampleCode = sampleCode;
        ViewBag.Area = area;
        ViewBag.Result = result;
        return View("Calculator");
    }

    public async Task<IActionResult> Samples(string? q)
    {
        ViewData["Title"] = "المسح الميداني";
        ViewData["Nav"] = "field";
        var samples = await _db.Samples.AsNoTracking().Include(s => s.Element).ThenInclude(e => e!.Municipality).OrderBy(s => s.Element!.Code).ThenBy(s => s.Code).ToListAsync();
        var inspections = await _db.Inspections.AsNoTracking().ToListAsync();
        if (!string.IsNullOrWhiteSpace(q))
            samples = samples.Where(s => ArabicText.Contains(s.Element?.Code, q) || ArabicText.Contains(s.Element?.Name, q)).ToList();
        ViewBag.Done = inspections.Select(i => (i.ElementId, i.SampleCode)).ToHashSet();
        ViewBag.Q = q;
        ViewBag.Elements = await _db.Elements.AsNoTracking().OrderBy(e => e.Code).ToListAsync();
        return View(samples);
    }

    [HttpPost]
    [Authorize(Policy = "Inspect")]
    public async Task<IActionResult> AddSample(int elementId, string code, decimal area)
    {
        code = (code ?? "").Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(code)) { TempData["Err"] = "رمز وحدة العينة مطلوب."; return RedirectToAction(nameof(Samples)); }
        _db.Samples.Add(new SampleUnit { ElementId = elementId, Code = code, AreaM2 = area <= 0 ? 225 : area, IsRequired = true });
        _log.Add(User, "عينة", "عنصر", elementId.ToString(), code);
        await _db.SaveChangesAsync();
        TempData["Ok"] = "أُضيفت وحدة العينة.";
        return RedirectToAction(nameof(Samples));
    }
}
