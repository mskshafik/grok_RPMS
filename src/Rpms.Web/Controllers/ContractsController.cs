using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Rpms.Web.Controllers;

public class ContractsController : Controller
{
    private readonly AppDbContext _db;
    private readonly ActivityLog _log;
    public ContractsController(AppDbContext db, ActivityLog log) { _db = db; _log = log; }

    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "العقود والمقاولون";
        ViewData["Nav"] = "contracts";
        var contracts = await _db.Contracts.AsNoTracking().Include(c => c.Assignments).OrderBy(c => c.EndDate).ToListAsync();
        var orders = await _db.WorkOrders.AsNoTracking().Include(o => o.Costs).ToListAsync();
        ViewBag.Orders = orders;
        return View(contracts);
    }

    [HttpPost]
    [Authorize(Policy = "Manage")]
    public async Task<IActionResult> Create(string number, string title, string contractor, DateTime startDate, DateTime endDate, decimal value, string? notes)
    {
        number = (number ?? "").Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(number) || string.IsNullOrWhiteSpace(contractor) || endDate < startDate)
        { TempData["Err"] = "أكمل بيانات العقد وتأكد أن تاريخ النهاية بعد البداية."; return RedirectToAction(nameof(Index)); }
        if (await _db.Contracts.AnyAsync(c => c.Number == number))
        { TempData["Err"] = "رقم العقد مستخدم."; return RedirectToAction(nameof(Index)); }
        _db.Contracts.Add(new Contract { Number = number, Title = title?.Trim() ?? number, Contractor = contractor.Trim(), StartDate = startDate, EndDate = endDate, Value = value, Notes = notes ?? "" });
        _log.Add(User, "إنشاء", "عقد", number, contractor);
        await _db.SaveChangesAsync();
        TempData["Ok"] = "أُضيف العقد.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [Authorize(Policy = "Manage")]
    public async Task<IActionResult> Close(int id)
    {
        var contract = await _db.Contracts.FirstOrDefaultAsync(c => c.Id == id);
        if (contract is null) return NotFound();
        contract.IsClosed = true;
        _log.Add(User, "إغلاق", "عقد", contract.Number, contract.Contractor);
        await _db.SaveChangesAsync();
        TempData["Ok"] = "أُغلق العقد.";
        return RedirectToAction(nameof(Index));
    }
}

public class AssignmentsController : Controller
{
    private readonly AppDbContext _db;
    private readonly ActivityLog _log;
    public AssignmentsController(AppDbContext db, ActivityLog log) { _db = db; _log = log; }

    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "تعميد العناصر";
        ViewData["Nav"] = "assign";
        ViewBag.Contracts = await _db.Contracts.AsNoTracking().Where(c => !c.IsClosed).OrderBy(c => c.Number).ToListAsync();
        ViewBag.Elements = await _db.Elements.AsNoTracking().OrderBy(e => e.Code).ToListAsync();
        var rows = await _db.Assignments.AsNoTracking().Include(a => a.Contract).Include(a => a.Element).ThenInclude(e => e!.Municipality).OrderBy(a => a.EndDate).ToListAsync();
        return View(rows);
    }

    [HttpPost]
    [Authorize(Policy = "Manage")]
    public async Task<IActionResult> Create(int contractId, int elementId, DateTime startDate, DateTime endDate, string? notes)
    {
        if (endDate < startDate) { TempData["Err"] = "تاريخ نهاية التعميد قبل بدايته."; return RedirectToAction(nameof(Index)); }
        _db.Assignments.Add(new Assignment { ContractId = contractId, ElementId = elementId, StartDate = startDate, EndDate = endDate, Notes = notes ?? "" });
        _log.Add(User, "تعميد", "عنصر", elementId.ToString(), "عقد " + contractId);
        await _db.SaveChangesAsync();
        TempData["Ok"] = "عُمّد العنصر على العقد.";
        return RedirectToAction(nameof(Index));
    }
}
