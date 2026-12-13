using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Rpms.Web.Controllers;

public class SurveysController : Controller
{
    private readonly AppDbContext _db;
    private readonly ActivityLog _log;
    private readonly ConditionService _condition;
    private readonly AppConfig _config;
    public SurveysController(AppDbContext db, ActivityLog log, ConditionService condition, AppConfig config)
    {
        _db = db; _log = log; _condition = condition; _config = config;
    }

    public async Task<IActionResult> Index(BatchStatus? status)
    {
        ViewData["Title"] = "دفعات المسح وجودة البيانات";
        ViewData["Nav"] = "surveys";
        var batches = await _db.Batches.AsNoTracking().Include(b => b.ImportedBy).OrderByDescending(b => b.ImportedAt).ToListAsync();
        ViewBag.Counts = batches.GroupBy(b => b.Status).ToDictionary(g => g.Key, g => g.Count());
        if (status is BatchStatus st) batches = batches.Where(b => b.Status == st).ToList();
        ViewBag.Status = status;
        return View(batches);
    }

    public async Task<IActionResult> Details(int id)
    {
        var batch = await _db.Batches.Include(b => b.Readings).ThenInclude(r => r.Element).Include(b => b.ImportedBy).Include(b => b.ApprovedBy).FirstOrDefaultAsync(b => b.Id == id);
        if (batch is null) return NotFound();
        ViewData["Title"] = batch.Number;
        ViewData["Nav"] = "surveys";
        return View(batch);
    }

    public async Task<IActionResult> Schedule(int? m)
    {
        ViewData["Title"] = "جدولة المسوحات";
        ViewData["Nav"] = "schedule";
        int months = await _config.Int("survey.staleMonths", 24);
        var elements = await _db.Elements.AsNoTracking().Include(e => e.Municipality).Where(e => m == null || e.MunicipalityId == m).OrderBy(e => e.LastSurveyAt).ToListAsync();
        ViewBag.Months = months;
        ViewBag.Munis = await _db.Municipalities.AsNoTracking().OrderBy(x => x.Name).ToListAsync();
        ViewBag.M = m;
        ViewBag.Cutoff = Clock.Today.AddMonths(-months);
        return View(elements);
    }

    [HttpGet]
    public IActionResult Template()
    {
        var bytes = CsvFile.Make(
            new[] { "elementCode", "iri", "cracking", "rut", "deflection", "friction" },
            new[] { new string?[] { "R-0001", "2.1", "8", "4", "0.45", "55" } });
        return File(bytes, "text/csv", "survey-template.csv");
    }

    [HttpPost]
    [Authorize(Policy = "Engineer")]
    public async Task<IActionResult> Import(string title, string agency, string deviceName, DateTime? calibrationDate, DateTime surveyDate, IFormFile file)
    {
        if (file is null || file.Length == 0) { TempData["Err"] = "أرفق ملف القراءات."; return RedirectToAction(nameof(Index)); }
        using var reader = new StreamReader(file.OpenReadStream());
        var table = CsvFile.Parse(await reader.ReadToEndAsync());
        if (table.Count < 2) { TempData["Err"] = "الملف فارغ."; return RedirectToAction(nameof(Index)); }
        int n = await _db.Batches.CountAsync() + 1;
        var batch = new SurveyBatch
        {
            Number = $"SB-{n:000}",
            Title = string.IsNullOrWhiteSpace(title) ? "دفعة مسح" : title.Trim(),
            Agency = agency?.Trim() ?? "",
            DeviceName = deviceName?.Trim() ?? "",
            CalibrationDate = calibrationDate,
            SurveyDate = surveyDate == default ? Clock.Today : surveyDate,
            ImportedByUserId = User.Id(),
            ImportedAt = Clock.Now,
            Status = BatchStatus.Imported
        };
        var elements = await _db.Elements.AsNoTracking().ToDictionaryAsync(e => e.Code.ToUpperInvariant());
        bool stale = calibrationDate is null || calibrationDate.Value.Date < Clock.Today.AddYears(-1);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in table.Skip(1))
        {
            if (row.Length < 6) continue;
            string code = row[0].Trim().ToUpperInvariant();
            bool duplicate = !seen.Add(code);
            bool exists = elements.ContainsKey(code);
            decimal? iri = Num(row, 1), crack = Num(row, 2), rut = Num(row, 3), defl = Num(row, 4), fric = Num(row, 5);
            var findings = SurveyRules.Evaluate(code, exists, duplicate, iri, crack, rut, defl, fric, stale);
            batch.Readings.Add(new SurveyReading
            {
                ElementCode = code,
                ElementId = exists ? elements[code].Id : null,
                Iri = iri, CrackingPct = crack, RutMm = rut, DeflectionMm = defl, Friction = fric,
                IsValid = findings.All(f => !f.IsError),
                Flags = string.Join("؛ ", findings.Select(f => (f.IsError ? "خطأ: " : "تنبيه: ") + f.Message))
            });
        }
        batch.ReadingCount = batch.Readings.Count;
        batch.ErrorCount = batch.Readings.Count(r => !r.IsValid);
        batch.WarningCount = batch.Readings.Count(r => r.IsValid && r.Flags.Length > 0);
        batch.Status = batch.ErrorCount > 0 ? BatchStatus.InReview : BatchStatus.Verified;
        _db.Batches.Add(batch);
        _log.Add(User, "استيراد", "دفعة مسح", batch.Number, batch.Title);
        await _db.SaveChangesAsync();
        TempData["Ok"] = "استُوردت الدفعة وهي بانتظار اعتماد شخص آخر.";
        return RedirectToAction(nameof(Details), new { id = batch.Id });
    }

    [HttpPost]
    [Authorize(Policy = "Manage")]
    public async Task<IActionResult> Decide(int id, string decision, string? note)
    {
        var batch = await _db.Batches.Include(b => b.Readings).FirstOrDefaultAsync(b => b.Id == id);
        if (batch is null) return NotFound();
        if (batch.Status is BatchStatus.Accepted or BatchStatus.Rejected)
        { TempData["Err"] = "هذه الدفعة مغلقة."; return RedirectToAction(nameof(Details), new { id }); }
        if (!Duties.CanApprove(User.Id(), batch.ImportedByUserId))
        { TempData["Err"] = "فصل المهام: لا يعتمد الدفعة من استوردها."; return RedirectToAction(nameof(Details), new { id }); }
        if (decision == "accept")
        {
            if (batch.Readings.Any(r => !r.IsValid))
            { TempData["Err"] = "لا تُقبل دفعة فيها أخطاء. أعد الاستيراد بعد التصحيح."; return RedirectToAction(nameof(Details), new { id }); }
            foreach (var reading in batch.Readings.Where(r => r.IsValid))
                await _condition.ApplySurvey(reading, batch.SurveyDate);
            batch.Status = BatchStatus.Accepted;
        }
        else batch.Status = BatchStatus.Rejected;
        batch.ApprovedByUserId = User.Id();
        batch.DecidedAt = Clock.Now;
        batch.DecisionNote = note?.Trim() ?? "";
        _log.Add(User, decision == "accept" ? "اعتماد" : "رفض", "دفعة مسح", batch.Number, batch.DecisionNote);
        await _db.SaveChangesAsync();
        TempData["Ok"] = decision == "accept" ? "اعتُمدت الدفعة ودخل المؤشر المركّب في حساب العناصر." : "رُفضت الدفعة.";
        return RedirectToAction(nameof(Details), new { id });
    }

    private static decimal? Num(string[] row, int index)
    {
        if (index >= row.Length) return null;
        return decimal.TryParse(row[index], System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : null;
    }
}
