using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Rpms.Web.Controllers;

public class WorkOrdersController : Controller
{
    private readonly AppDbContext _db;
    private readonly ActivityLog _log;
    private readonly WorkflowService _flow;
    public WorkOrdersController(AppDbContext db, ActivityLog log, WorkflowService flow) { _db = db; _log = log; _flow = flow; }

    public async Task<IActionResult> Index(OrderStatus? status, string? q)
    {
        ViewData["Title"] = "أعمال الصيانة";
        ViewData["Nav"] = "orders";
        var list = await _db.WorkOrders.AsNoTracking().Include(o => o.Element).Include(o => o.Costs).Include(o => o.Contract).OrderByDescending(o => o.CreatedAt).ToListAsync();
        ViewBag.All = list;
        if (status is OrderStatus st) list = list.Where(o => o.Status == st).ToList();
        if (!string.IsNullOrWhiteSpace(q))
            list = list.Where(o => ArabicText.Contains(o.Number, q) || ArabicText.Contains(o.Title, q) || ArabicText.Contains(o.Element?.Code, q) || ArabicText.Contains(o.Contractor, q)).ToList();
        ViewBag.Status = status; ViewBag.Q = q;
        ViewBag.Elements = await _db.Elements.AsNoTracking().OrderBy(e => e.Code).ToListAsync();
        ViewBag.Contracts = await _db.Contracts.AsNoTracking().Where(c => !c.IsClosed).OrderBy(c => c.Number).ToListAsync();
        return View(list);
    }

    public async Task<IActionResult> Details(int id)
    {
        var order = await _db.WorkOrders.Include(o => o.Element).ThenInclude(e => e!.Municipality).Include(o => o.Costs).Include(o => o.Contract).FirstOrDefaultAsync(o => o.Id == id);
        if (order is null) return NotFound();
        ViewData["Title"] = order.Number;
        ViewData["Nav"] = "orders";
        return View(order);
    }

    [HttpPost]
    [Authorize(Policy = "Engineer")]
    public async Task<IActionResult> Create(int elementId, TreatKind treatment, string title, decimal plannedArea, int? contractId, DateTime? dueAt, string? notes)
    {
        var element = await _db.Elements.FirstOrDefaultAsync(e => e.Id == elementId);
        if (element is null || string.IsNullOrWhiteSpace(title)) { TempData["Err"] = "العنصر والعنوان مطلوبان."; return RedirectToAction(nameof(Index)); }
        var contract = contractId is int cid ? await _db.Contracts.FirstOrDefaultAsync(c => c.Id == cid) : null;
        var order = await _flow.OpenOrder(element, OrderSource.Manual, null, treatment, title.Trim(), plannedArea, contract?.Contractor ?? "", contract?.Id, dueAt, User.Id(), notes);
        _log.Add(User, "إنشاء", "أمر صيانة", order.Number, title);
        await _db.SaveChangesAsync();
        TempData["Ok"] = "أُنشئ الأمر " + order.Number;
        return RedirectToAction(nameof(Details), new { id = order.Id });
    }

    [HttpPost]
    [Authorize(Policy = "Engineer")]
    public async Task<IActionResult> AddCost(int id, CostKind kind, string description, decimal quantity, string unit, decimal unitCost)
    {
        var order = await _db.WorkOrders.FirstOrDefaultAsync(o => o.Id == id);
        if (order is null) return NotFound();
        if (order.Status is OrderStatus.Completed or OrderStatus.Cancelled) { TempData["Err"] = "لا تُضاف تكلفة إلى أمر مغلق."; return RedirectToAction(nameof(Details), new { id }); }
        if (quantity <= 0 || string.IsNullOrWhiteSpace(description)) { TempData["Err"] = "الوصف والكمية مطلوبان."; return RedirectToAction(nameof(Details), new { id }); }
        _db.CostLines.Add(new CostLine { WorkOrderId = id, Kind = kind, Description = description.Trim(), Quantity = quantity, Unit = unit?.Trim() ?? "", UnitCost = unitCost, Total = Math.Round(quantity * unitCost, 2) });
        _log.Add(User, "تكلفة", "أمر صيانة", order.Number, description);
        await _db.SaveChangesAsync();
        TempData["Ok"] = "أُضيف بند التكلفة.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [Authorize(Policy = "Engineer")]
    public async Task<IActionResult> Progress(int id, int progressPct, decimal executedArea)
    {
        var order = await _db.WorkOrders.FirstOrDefaultAsync(o => o.Id == id);
        if (order is null) return NotFound();
        if (order.Status == OrderStatus.Completed) return RedirectToAction(nameof(Details), new { id });
        order.Status = OrderStatus.InProgress;
        order.ProgressPct = Math.Clamp(progressPct, 0, 99);
        order.ExecutedArea = executedArea;
        _log.Add(User, "تحديث", "أمر صيانة", order.Number, progressPct + "%");
        await _db.SaveChangesAsync();
        TempData["Ok"] = "حُدّث التقدّم.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [Authorize(Policy = "Engineer")]
    public async Task<IActionResult> Complete(int id, decimal executedArea)
    {
        var order = await _db.WorkOrders.Include(o => o.Element).FirstOrDefaultAsync(o => o.Id == id);
        if (order is null) return NotFound();
        if (order.Status == OrderStatus.Cancelled) { TempData["Err"] = "الأمر ملغى."; return RedirectToAction(nameof(Details), new { id }); }
        await _flow.Complete(order, executedArea, User.Id());
        _log.Add(User, "إكمال", "أمر صيانة", order.Number, "تحديث سجل العنصر " + order.Element?.Code);
        await _db.SaveChangesAsync();
        TempData["Ok"] = "اكتمل الأمر وحُدّث سجل العنصر، فانعكست الحالة على التوصية والتوقعات.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [Authorize(Policy = "Manage")]
    public async Task<IActionResult> Cancel(int id)
    {
        var order = await _db.WorkOrders.FirstOrDefaultAsync(o => o.Id == id);
        if (order is null) return NotFound();
        order.Status = OrderStatus.Cancelled;
        _log.Add(User, "إلغاء", "أمر صيانة", order.Number, order.Title);
        await _db.SaveChangesAsync();
        TempData["Ok"] = "أُلغي الأمر.";
        return RedirectToAction(nameof(Details), new { id });
    }

    public async Task<IActionResult> Export()
    {
        var list = await _db.WorkOrders.AsNoTracking().Include(o => o.Element).Include(o => o.Costs).ToListAsync();
        var bytes = CsvFile.Make(
            new[] { "الرقم", "العنوان", "العنصر", "الحالة", "المعالجة", "المقاول", "المساحة", "التكلفة", "الإنجاز" },
            list.Select(o => new string?[] { o.Number, o.Title, o.Element?.Code, Labels.OrderStatusName(o.Status), Labels.Treat(o.Treatment), o.Contractor, o.ExecutedArea.ToString(), o.Costs.Sum(c => c.Total).ToString(), o.ProgressPct.ToString() }));
        return File(bytes, "text/csv", "work-orders.csv");
    }
}
