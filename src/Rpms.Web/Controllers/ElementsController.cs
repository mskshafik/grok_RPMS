using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Rpms.Web.Controllers;

public class ElementsController : Controller
{
    private readonly AppDbContext _db;
    private readonly ActivityLog _log;
    public ElementsController(AppDbContext db, ActivityLog log) { _db = db; _log = log; }

    public async Task<IActionResult> Index([FromQuery] ElementQuery query)
    {
        ViewData["Title"] = "عناصر الشبكة";
        ViewData["Nav"] = "elements";
        await Filters();
        var all = await ElementFilters.Load(_db, query);
        var page = Pages.Slice(all, query.P);
        ViewBag.Query = query;
        ViewBag.Pager = page.Pager;
        return View(page.Items);
    }

    public async Task<IActionResult> Details(int id)
    {
        var element = await _db.Elements
            .Include(e => e.Municipality).Include(e => e.District).Include(e => e.Sector)
            .Include(e => e.Lanes).Include(e => e.Samples).Include(e => e.Assets)
            .Include(e => e.Inspections).ThenInclude(i => i.Distresses)
            .Include(e => e.Inspections).ThenInclude(i => i.Inspector)
            .FirstOrDefaultAsync(e => e.Id == id);
        if (element is null) return NotFound();
        ViewData["Title"] = element.Code;
        ViewData["Nav"] = "elements";
        return View(new ElementPage
        {
            Element = element,
            Complaints = await _db.Complaints.AsNoTracking().Where(c => c.ElementId == id).OrderByDescending(c => c.CreatedAt).ToListAsync(),
            Orders = await _db.WorkOrders.AsNoTracking().Include(o => o.Costs).Where(o => o.ElementId == id).OrderByDescending(o => o.CreatedAt).ToListAsync(),
            Assignments = await _db.Assignments.AsNoTracking().Include(a => a.Contract).Where(a => a.ElementId == id).ToListAsync(),
            Items = await _db.PlanItems.AsNoTracking().Include(i => i.Plan).Where(i => i.ElementId == id).ToListAsync(),
            Pcr = await _db.PcrSnapshots.AsNoTracking().Where(p => p.ElementId == id).OrderByDescending(p => p.ComputedAt).ToListAsync()
        });
    }

    [Authorize(Policy = "Engineer")]
    public async Task<IActionResult> Create() 
    {
        ViewData["Title"] = "عنصر جديد";
        ViewData["Nav"] = "elements";
        await Filters();
        return View("Form", new NetworkElement { Surface = SurfaceKind.Asphalt, Status = OpStatus.Active, Class = RoadClass.C, Kind = ElementKind.Section });
    }

    [Authorize(Policy = "Engineer")]
    public async Task<IActionResult> Edit(int id)
    {
        var element = await _db.Elements.FirstOrDefaultAsync(e => e.Id == id);
        if (element is null) return NotFound();
        ViewData["Title"] = "تعديل " + element.Code;
        ViewData["Nav"] = "elements";
        await Filters();
        return View("Form", element);
    }

    [HttpPost]
    [Authorize(Policy = "Engineer")]
    public async Task<IActionResult> Save(int id, string code, string name, ElementKind kind, RoadClass roadClass, SurfaceKind surface, OpStatus status, int municipalityId, int? districtId, string? fromPoint, string? toPoint, decimal lengthKm, decimal widthM, decimal areaM2, int laneCount, double lat, double lng, string? notes)
    {
        code = (code ?? "").Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name))
        {
            TempData["Err"] = "الرمز والاسم مطلوبان.";
            return RedirectToAction(id == 0 ? nameof(Create) : nameof(Edit), new { id });
        }
        var muni = await _db.Municipalities.FirstOrDefaultAsync(m => m.Id == municipalityId);
        if (muni is null) { TempData["Err"] = "اختر بلدية صحيحة."; return RedirectToAction(nameof(Index)); }
        if (areaM2 <= 0 && lengthKm > 0 && widthM > 0) areaM2 = Math.Round(lengthKm * widthM * 1000m, 0);
        bool duplicate = await _db.Elements.AnyAsync(e => e.Code == code && e.Id != id);
        if (duplicate) { TempData["Err"] = "الرمز مستخدم لعنصر آخر."; return RedirectToAction(id == 0 ? nameof(Create) : nameof(Edit), new { id }); }

        NetworkElement element;
        string action;
        if (id == 0)
        {
            element = new NetworkElement();
            _db.Elements.Add(element);
            action = "إنشاء";
            ElementCondition.SetGis(element, null);
        }
        else
        {
            element = await _db.Elements.FirstAsync(e => e.Id == id);
            action = "تعديل";
        }
        element.Code = code;
        element.Name = name.Trim();
        element.Kind = kind;
        element.Class = roadClass;
        element.Surface = surface;
        element.Status = status;
        element.MunicipalityId = muni.Id;
        element.SectorId = muni.SectorId;
        element.DistrictId = districtId;
        element.FromPoint = fromPoint?.Trim() ?? "";
        element.ToPoint = toPoint?.Trim() ?? "";
        element.LengthKm = lengthKm;
        element.WidthM = widthM;
        element.AreaM2 = areaM2;
        element.LaneCount = laneCount;
        element.Lat = lat == 0 ? muni.CenterLat : lat;
        element.Lng = lng == 0 ? muni.CenterLng : lng;
        element.Notes = notes?.Trim() ?? "";
        element.GeoJson = RoadGeometry.For(element);
        _log.Add(User, action, "عنصر", code, name);
        await _db.SaveChangesAsync();
        TempData["Ok"] = "حُفظ العنصر " + code;
        return RedirectToAction(nameof(Details), new { id = element.Id });
    }

    public async Task<IActionResult> Export([FromQuery] ElementQuery query)
    {
        var rows = await ElementFilters.Load(_db, query);
        var bytes = CsvFile.Make(
            new[] { "الرمز", "الاسم", "النوع", "التصنيف", "البلدية", "الحي", "الطول كم", "العرض م", "المساحة", "المسارات", "UDI", "PCI", "PCR", "الحالة", "التشغيل" },
            rows.Select(e => new string?[] { e.Code, e.Name, Labels.Kind(e.Kind), e.Class.ToString(), e.Municipality?.Name, e.District?.Name, e.LengthKm.ToString(), e.WidthM.ToString(), e.AreaM2.ToString(), e.LaneCount.ToString(), e.Udi?.ToString(), e.Pci?.ToString(), e.Pcr?.ToString(), Labels.Band(e.Band), Labels.Op(e.Status) }));
        return File(bytes, "text/csv", "elements.csv");
    }

    [Authorize(Policy = "Engineer")]
    public IActionResult Import()
    {
        ViewData["Title"] = "استيراد الجرد";
        ViewData["Nav"] = "elements";
        return View();
    }

    [HttpGet]
    public IActionResult Template()
    {
        var bytes = CsvFile.Make(
            new[] { "code", "name", "kind", "municipality", "district", "class", "lengthKm", "widthM", "lanes", "lat", "lng" },
            new[] { new string?[] { "R-1000", "طريق جديد", "مقطع", "نمار", "طويق", "B", "1.2", "12", "2", "24.63", "46.68" } });
        return File(bytes, "text/csv", "gis-template.csv");
    }

    [HttpPost]
    [Authorize(Policy = "Engineer")]
    public async Task<IActionResult> Import(IFormFile file)
    {
        if (file is null || file.Length == 0) { TempData["Err"] = "اختر ملف CSV."; return RedirectToAction(nameof(Import)); }
        using var reader = new StreamReader(file.OpenReadStream());
        var table = CsvFile.Parse(await reader.ReadToEndAsync());
        if (table.Count < 2) { TempData["Err"] = "الملف لا يحتوي صفوف بيانات."; return RedirectToAction(nameof(Import)); }
        var munis = await _db.Municipalities.Include(m => m.Districts).ToListAsync();
        int created = 0, updated = 0, skipped = 0;
        foreach (var row in table.Skip(1))
        {
            if (row.Length < 6) { skipped++; continue; }
            string code = row[0].Trim().ToUpperInvariant();
            var muni = munis.FirstOrDefault(m => ArabicText.Norm(m.Name) == ArabicText.Norm(row[3]));
            if (string.IsNullOrWhiteSpace(code) || muni is null) { skipped++; continue; }
            var district = muni.Districts.FirstOrDefault(d => ArabicText.Norm(d.Name) == ArabicText.Norm(row.ElementAtOrDefault(4)));
            var element = await _db.Elements.FirstOrDefaultAsync(e => e.Code == code);
            if (element is null)
            {
                element = new NetworkElement { Code = code };
                ElementCondition.SetGis(element, null);
                _db.Elements.Add(element);
                created++;
            }
            else updated++;
            element.Name = row[1];
            element.Kind = ParseKind(row[2]);
            element.MunicipalityId = muni.Id;
            element.SectorId = muni.SectorId;
            element.DistrictId = district?.Id;
            element.Class = Enum.TryParse<RoadClass>(row.ElementAtOrDefault(5), true, out var road) ? road : RoadClass.C;
            element.LengthKm = Dec(row, 6);
            element.WidthM = Dec(row, 7);
            element.LaneCount = (int)Dec(row, 8);
            element.Lat = (double)(Dec(row, 9) == 0 ? (decimal)muni.CenterLat : Dec(row, 9));
            element.Lng = (double)(Dec(row, 10) == 0 ? (decimal)muni.CenterLng : Dec(row, 10));
            if (element.AreaM2 <= 0 && element.LengthKm > 0 && element.WidthM > 0)
                element.AreaM2 = Math.Round(element.LengthKm * element.WidthM * 1000m, 0);
            element.Surface = SurfaceKind.Asphalt;
            element.GeoJson = RoadGeometry.For(element);
        }
        _log.Add(User, "استيراد", "جرد", file.FileName, $"جديد {created} / محدّث {updated} / متجاوز {skipped}");
        await _db.SaveChangesAsync();
        TempData["Ok"] = $"تم الاستيراد: {created} جديداً، {updated} محدّثاً، {skipped} متجاوزاً.";
        return RedirectToAction(nameof(Index));
    }

    private async Task Filters()
    {
        ViewBag.Munis = await _db.Municipalities.AsNoTracking().Include(m => m.Districts).OrderBy(m => m.Name).ToListAsync();
        ViewBag.Sectors = await _db.Sectors.AsNoTracking().OrderBy(s => s.Name).ToListAsync();
    }

    private static ElementKind ParseKind(string? value)
    {
        var v = ArabicText.Norm(value);
        if (v.Contains("تقاطع") || v == "i") return ElementKind.Intersection;
        if (v.Contains("منطق") || v == "g") return ElementKind.Region;
        if (v.Contains("فرعي") || v.Contains("شارع") || v == "l") return ElementKind.LocalStreet;
        return ElementKind.Section;
    }

    private static decimal Dec(string[] row, int index)
    {
        if (index >= row.Length) return 0;
        return decimal.TryParse(row[index], System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 0;
    }
}
