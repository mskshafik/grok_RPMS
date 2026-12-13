using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Rpms.Web.Controllers;

public class ComplaintsController : Controller
{
    private readonly AppDbContext _db;
    private readonly ActivityLog _log;
    private readonly WorkflowService _flow;
    public ComplaintsController(AppDbContext db, ActivityLog log, WorkflowService flow) { _db = db; _log = log; _flow = flow; }

    public async Task<IActionResult> Index(string? q, TicketStatus? status, TicketPriority? priority, int? teamId)
    {
        ViewData["Title"] = "البلاغات";
        ViewData["Nav"] = "complaints";
        var list = await _db.Complaints.AsNoTracking().Include(c => c.Element).ThenInclude(e => e!.Municipality).Include(c => c.Team).OrderByDescending(c => c.CreatedAt).ToListAsync();
        ViewBag.All = list;
        if (!string.IsNullOrWhiteSpace(q))
            list = list.Where(c => ArabicText.Contains(c.Number, q) || ArabicText.Contains(c.Title, q) || ArabicText.Contains(c.Element?.Code, q) || ArabicText.Contains(c.Element?.Name, q)).ToList();
        if (status is TicketStatus st) list = list.Where(c => c.Status == st).ToList();
        if (priority is TicketPriority pr) list = list.Where(c => c.Priority == pr).ToList();
        if (teamId is int tid) list = list.Where(c => c.TeamId == tid).ToList();
        ViewBag.Q = q; ViewBag.Status = status; ViewBag.Priority = priority; ViewBag.TeamId = teamId;
        ViewBag.Teams = await _db.Teams.AsNoTracking().OrderBy(t => t.Name).ToListAsync();
        ViewBag.Elements = await _db.Elements.AsNoTracking().OrderBy(e => e.Code).ToListAsync();
        return View(list);
    }

    [HttpPost]
    [Authorize(Policy = "Engineer")]
    public async Task<IActionResult> Create(string title, int elementId, TicketKind kind, TicketPriority priority, int? teamId, string? description, string? reporterName, string? reporterPhone)
    {
        if (string.IsNullOrWhiteSpace(title)) { TempData["Err"] = "عنوان البلاغ مطلوب."; return RedirectToAction(nameof(Index)); }
        var complaint = new Complaint
        {
            Number = await _flow.NextComplaintNumber(),
            Title = title.Trim(),
            ElementId = elementId,
            Kind = kind,
            Priority = priority,
            Status = TicketStatus.New,
            TeamId = teamId,
            Description = description?.Trim() ?? "",
            ReporterName = reporterName?.Trim() ?? "",
            ReporterPhone = reporterPhone?.Trim() ?? "",
            CreatedAt = Clock.Now,
            SlaDays = await _flow.DefaultSla(priority)
        };
        _db.Complaints.Add(complaint);
        _log.Add(User, "إنشاء", "بلاغ", complaint.Number, title);
        await _db.SaveChangesAsync();
        TempData["Ok"] = "سُجّل البلاغ " + complaint.Number + " بمهلة " + complaint.SlaDays + " يوماً.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [Authorize(Policy = "Engineer")]
    public async Task<IActionResult> Respond(int id)
    {
        var complaint = await _db.Complaints.FirstOrDefaultAsync(c => c.Id == id);
        if (complaint is null) return NotFound();
        if (complaint.Status == TicketStatus.New) complaint.Status = TicketStatus.InProgress;
        complaint.RespondedAt ??= Clock.Now;
        _log.Add(User, "استجابة", "بلاغ", complaint.Number, complaint.Title);
        await _db.SaveChangesAsync();
        TempData["Ok"] = "سُجّلت الاستجابة.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [Authorize(Policy = "Engineer")]
    public async Task<IActionResult> Close(int id)
    {
        var complaint = await _db.Complaints.FirstOrDefaultAsync(c => c.Id == id);
        if (complaint is null) return NotFound();
        complaint.Status = TicketStatus.Closed;
        complaint.RespondedAt ??= Clock.Now;
        complaint.ClosedAt = Clock.Now;
        _log.Add(User, "إغلاق", "بلاغ", complaint.Number, complaint.Title);
        await _db.SaveChangesAsync();
        TempData["Ok"] = "أُغلق البلاغ.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [Authorize(Policy = "Engineer")]
    public async Task<IActionResult> ToOrder(int id)
    {
        var complaint = await _db.Complaints.Include(c => c.Element).FirstOrDefaultAsync(c => c.Id == id);
        if (complaint?.Element is null) return NotFound();
        if (complaint.WorkOrderId is not null) { TempData["Err"] = "البلاغ مرتبط بأمر بالفعل."; return RedirectToAction(nameof(Index)); }
        var treat = complaint.Kind == TicketKind.Pothole ? TreatKind.Patching : TreatKind.Preventive;
        var order = await _flow.OpenOrder(complaint.Element, OrderSource.Complaint, complaint.Id, treat, complaint.Title, Math.Min(complaint.Element.AreaM2, 500), "", null, complaint.CreatedAt.Date.AddDays(complaint.SlaDays), User.Id());
        complaint.WorkOrderId = order.Id;
        complaint.Status = TicketStatus.Converted;
        complaint.RespondedAt ??= Clock.Now;
        _log.Add(User, "تحويل", "بلاغ", complaint.Number, order.Number);
        await _db.SaveChangesAsync();
        TempData["Ok"] = "حُوّل البلاغ إلى الأمر " + order.Number;
        return RedirectToAction("Details", "WorkOrders", new { id = order.Id });
    }

    public async Task<IActionResult> Export()
    {
        var list = await _db.Complaints.AsNoTracking().Include(c => c.Element).Include(c => c.Team).ToListAsync();
        var bytes = CsvFile.Make(
            new[] { "الرقم", "العنوان", "النوع", "الأولوية", "الحالة", "العنصر", "الفريق", "المهلة", "التاريخ" },
            list.Select(c => new string?[] { c.Number, c.Title, Labels.TicketKindName(c.Kind), Labels.Priority(c.Priority), Labels.TicketStatusName(c.Status), c.Element?.Code, c.Team?.Name, c.SlaDays.ToString(), Fmt.DateShort(c.CreatedAt) }));
        return File(bytes, "text/csv", "complaints.csv");
    }
}
