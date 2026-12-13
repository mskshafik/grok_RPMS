using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Rpms.Web.Controllers;

public class PlansController : Controller
{
    private readonly AppDbContext _db;
    private readonly ActivityLog _log;
    private readonly AppConfig _config;
    private readonly WorkflowService _flow;
    public PlansController(AppDbContext db, ActivityLog log, AppConfig config, WorkflowService flow)
    {
        _db = db; _log = log; _config = config; _flow = flow;
    }

    public async Task<IActionResult> Index(int? year, int? m, ItemStatus? status)
    {
        ViewData["Title"] = "خطة الصيانة السنوية";
        ViewData["Nav"] = "plan";
        int y = year ?? Clock.Today.Year;
        var plan = await _db.Plans.Include(p => p.Items).ThenInclude(i => i.Element).ThenInclude(e => e!.Municipality).Include(p => p.Budgets).FirstOrDefaultAsync(p => p.Year == y);
        var prices = await _config.Prices();
        var elements = await _db.Elements.AsNoTracking().Include(e => e.Municipality).Where(e => e.Udi != null && e.Status == OpStatus.Active).ToListAsync();
        var recommendations = elements
            .Select(e => new { Element = e, Treat = TreatMatrix.Suggest(e.Udi), Price = prices.TryGetValue(TreatMatrix.Suggest(e.Udi), out var p) ? p : 0 })
            .Where(x => x.Treat != TreatKind.Monitor)
            .Select(x => new
            {
                x.Element,
                x.Treat,
                x.Price,
                Cost = Math.Round(x.Element.AreaM2 * x.Price, 0),
                Priority = TreatMatrix.Priority(x.Element.Udi ?? 0, x.Element.Class, x.Element.AreaM2)
            })
            .OrderByDescending(x => x.Priority)
            .ToList();
        if (m is int mid) recommendations = recommendations.Where(r => r.Element.MunicipalityId == mid).ToList();
        ViewBag.Plan = plan;
        ViewBag.Year = y;
        ViewBag.Recommendations = recommendations;
        ViewBag.Munis = await _db.Municipalities.AsNoTracking().OrderBy(x => x.Name).ToListAsync();
        ViewBag.M = m;
        ViewBag.Status = status;
        var items = plan?.Items.AsEnumerable() ?? Enumerable.Empty<PlanItem>();
        if (m is int mid2) items = items.Where(i => i.Element?.MunicipalityId == mid2);
        if (status is ItemStatus st) items = items.Where(i => i.Status == st);
        ViewBag.Items = items.OrderByDescending(i => i.Priority).ToList();
        var budgets = new List<MuniBudgetRow>();
        if (plan is not null)
        {
            var munis = await _db.Municipalities.AsNoTracking().OrderBy(x => x.Name).ToListAsync();
            foreach (var muni in munis)
            {
                var mine = plan.Items.Where(i => i.Element?.MunicipalityId == muni.Id).ToList();
                budgets.Add(new MuniBudgetRow
                {
                    MunicipalityId = muni.Id,
                    Name = muni.Name,
                    Budget = plan.Budgets.FirstOrDefault(b => b.MunicipalityId == muni.Id)?.Amount ?? 0,
                    Approved = mine.Where(i => i.Status is ItemStatus.Approved or ItemStatus.InExecution or ItemStatus.Executed).Sum(i => i.Cost),
                    Proposed = mine.Where(i => i.Status == ItemStatus.Proposed).Sum(i => i.Cost),
                    Executed = mine.Where(i => i.Status == ItemStatus.Executed).Sum(i => i.Cost)
                });
            }
        }
        ViewBag.Budgets = budgets;
        return View();
    }

    [HttpPost]
    [Authorize(Policy = "Engineer")]
    public async Task<IActionResult> Add(int elementId, int? year)
    {
        int y = year ?? Clock.Today.Year;
        var plan = await EnsurePlan(y);
        var element = await _db.Elements.FirstOrDefaultAsync(e => e.Id == elementId);
        if (element?.Udi is null) { TempData["Err"] = "العنصر بلا مؤشر حالة."; return RedirectToAction(nameof(Index), new { year = y }); }
        if (await _db.PlanItems.AnyAsync(i => i.PlanId == plan.Id && i.ElementId == elementId && i.Status != ItemStatus.Rejected))
        { TempData["Err"] = "العنصر موجود في الخطة."; return RedirectToAction(nameof(Index), new { year = y }); }
        var treat = TreatMatrix.Suggest(element.Udi);
        decimal price = await _config.Price(treat);
        _db.PlanItems.Add(new PlanItem
        {
            PlanId = plan.Id,
            ElementId = element.Id,
            Treatment = treat,
            AreaM2 = element.AreaM2,
            UnitPrice = price,
            Cost = Math.Round(element.AreaM2 * price, 0),
            ConditionAtPlan = element.Udi,
            Priority = TreatMatrix.Priority(element.Udi.Value, element.Class, element.AreaM2),
            Status = ItemStatus.Proposed,
            CreatedByUserId = User.Id(),
            CreatedAt = Clock.Now
        });
        _log.Add(User, "إضافة", "بند خطة", element.Code, Labels.Treat(treat));
        await _db.SaveChangesAsync();
        TempData["Ok"] = "أُضيف البند بانتظار اعتماد مستخدم آخر.";
        return RedirectToAction(nameof(Index), new { year = y });
    }

    [HttpPost]
    [Authorize(Policy = "Manage")]
    public async Task<IActionResult> Decide(int id, string decision)
    {
        var item = await _db.PlanItems.Include(i => i.Element).Include(i => i.Plan).FirstOrDefaultAsync(i => i.Id == id);
        if (item is null) return NotFound();
        if (!Duties.CanApprove(User.Id(), item.CreatedByUserId))
        { TempData["Err"] = "فصل المهام: لا يعتمد البند من أضافه."; return RedirectToAction(nameof(Index), new { year = item.Plan?.Year }); }
        item.Status = decision == "reject" ? ItemStatus.Rejected : ItemStatus.Approved;
        item.ApprovedByUserId = User.Id();
        _log.Add(User, item.Status == ItemStatus.Approved ? "اعتماد" : "رفض", "بند خطة", item.Element?.Code ?? "", item.Cost.ToString());
        await _db.SaveChangesAsync();
        TempData["Ok"] = item.Status == ItemStatus.Approved ? "اعتُمد البند." : "رُفض البند.";
        return RedirectToAction(nameof(Index), new { year = item.Plan?.Year });
    }

    [HttpPost]
    [Authorize(Policy = "Engineer")]
    public async Task<IActionResult> ToOrder(int id)
    {
        var item = await _db.PlanItems.Include(i => i.Element).Include(i => i.Plan).FirstOrDefaultAsync(i => i.Id == id);
        if (item?.Element is null) return NotFound();
        if (item.Status is not (ItemStatus.Approved or ItemStatus.InExecution))
        { TempData["Err"] = "لا يُنشأ أمر إلا من بند معتمد."; return RedirectToAction(nameof(Index), new { year = item.Plan?.Year }); }
        var order = await _flow.OpenOrder(item.Element, OrderSource.Plan, item.Id, item.Treatment, Labels.Treat(item.Treatment) + " — " + item.Element.Code, item.AreaM2, "", null, Clock.Today.AddDays(30), User.Id());
        item.Status = ItemStatus.InExecution;
        item.WorkOrderId = order.Id;
        _log.Add(User, "أمر", "بند خطة", item.Element.Code, order.Number);
        await _db.SaveChangesAsync();
        TempData["Ok"] = "أُنشئ الأمر " + order.Number;
        return RedirectToAction("Details", "WorkOrders", new { id = order.Id });
    }

    [HttpPost]
    [Authorize(Policy = "Manage")]
    public async Task<IActionResult> Budget(int year, decimal total, List<int> municipalityId, List<decimal> amount)
    {
        var plan = await EnsurePlan(year);
        plan.TotalBudget = total;
        var existing = await _db.MunicipalityBudgets.Where(b => b.PlanId == plan.Id).ToListAsync();
        for (int i = 0; i < municipalityId.Count && i < amount.Count; i++)
        {
            var row = existing.FirstOrDefault(b => b.MunicipalityId == municipalityId[i]);
            if (row is null) _db.MunicipalityBudgets.Add(new MunicipalityBudget { PlanId = plan.Id, MunicipalityId = municipalityId[i], Amount = amount[i] });
            else row.Amount = amount[i];
        }
        if (total <= 0) plan.TotalBudget = amount.Sum();
        _log.Add(User, "ميزانية", "خطة", year.ToString(), plan.TotalBudget.ToString());
        await _db.SaveChangesAsync();
        TempData["Ok"] = "حُفظت الميزانية.";
        return RedirectToAction(nameof(Index), new { year });
    }

    private async Task<AnnualPlan> EnsurePlan(int year)
    {
        var plan = await _db.Plans.FirstOrDefaultAsync(p => p.Year == year);
        if (plan is not null) return plan;
        plan = new AnnualPlan { Year = year, Title = "خطة الصيانة السنوية " + year };
        _db.Plans.Add(plan);
        await _db.SaveChangesAsync();
        return plan;
    }
}

public class PreventiveController : Controller
{
    private readonly AppDbContext _db;
    private readonly ActivityLog _log;
    private readonly WorkflowService _flow;
    public PreventiveController(AppDbContext db, ActivityLog log, WorkflowService flow) { _db = db; _log = log; _flow = flow; }

    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "الصيانة الوقائية";
        ViewData["Nav"] = "preventive";
        ViewBag.Elements = await _db.Elements.AsNoTracking().OrderBy(e => e.Code).ToListAsync();
        var rows = await _db.Schedules.AsNoTracking().Include(s => s.Element).ThenInclude(e => e!.Municipality).OrderBy(s => s.NextDue).ToListAsync();
        return View(rows);
    }

    [HttpPost]
    [Authorize(Policy = "Engineer")]
    public async Task<IActionResult> Create(int elementId, string title, TreatKind treatment, int intervalMonths, DateTime nextDue)
    {
        if (string.IsNullOrWhiteSpace(title)) { TempData["Err"] = "عنوان الجدول مطلوب."; return RedirectToAction(nameof(Index)); }
        _db.Schedules.Add(new PreventiveSchedule
        {
            ElementId = elementId,
            Title = title.Trim(),
            Treatment = treatment,
            IntervalMonths = Math.Max(1, intervalMonths),
            NextDue = nextDue,
            IsActive = true
        });
        _log.Add(User, "إنشاء", "جدول وقائي", elementId.ToString(), title);
        await _db.SaveChangesAsync();
        TempData["Ok"] = "أُضيف جدول الصيانة الوقائية.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [Authorize(Policy = "Engineer")]
    public async Task<IActionResult> Generate(int id)
    {
        var schedule = await _db.Schedules.Include(s => s.Element).FirstOrDefaultAsync(s => s.Id == id);
        if (schedule?.Element is null) return NotFound();
        var order = await _flow.OpenOrder(schedule.Element, OrderSource.Preventive, schedule.Id, schedule.Treatment, schedule.Title, schedule.Element.AreaM2, "", null, schedule.NextDue, User.Id());
        _log.Add(User, "توليد", "جدول وقائي", schedule.Title, order.Number);
        await _db.SaveChangesAsync();
        TempData["Ok"] = "وُلّد الأمر " + order.Number;
        return RedirectToAction("Details", "WorkOrders", new { id = order.Id });
    }
}
