using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Rpms.Web.Controllers;

[ApiController]
[Route("api/v1")]
[IgnoreAntiforgeryToken]
public class ApiController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly KpiService _kpi;
    private readonly AppConfig _config;
    public ApiController(AppDbContext db, KpiService kpi, AppConfig config)
    {
        _db = db; _kpi = kpi; _config = config;
    }

    [AllowAnonymous]
    [HttpGet("health")]
    public async Task<IActionResult> Health()
    {
        bool dbOk = await _db.Database.CanConnectAsync();
        return Ok(new { status = dbOk ? "ok" : "degraded", database = dbOk ? "up" : "down", time = Clock.Now });
    }

    [AllowAnonymous]
    [HttpGet("elements")]
    public async Task<IActionResult> Elements(int? municipalityId, ElementKind? kind)
    {
        if (!await Allowed()) return Unauthorized();
        var list = await _db.Elements.AsNoTracking().Include(e => e.Municipality)
            .Where(e => municipalityId == null || e.MunicipalityId == municipalityId)
            .Where(e => kind == null || e.Kind == kind)
            .OrderBy(e => e.Code)
            .Select(e => new { e.Code, e.Name, kind = e.Kind.ToString(), municipality = e.Municipality!.Name, e.AreaM2, e.LengthKm, udi = e.Udi, pci = e.Pci, pcr = e.Pcr, band = e.Band.ToString(), e.Lat, e.Lng })
            .ToListAsync();
        return Ok(list);
    }

    [AllowAnonymous]
    [HttpGet("elements/{code}")]
    public async Task<IActionResult> Element(string code)
    {
        if (!await Allowed()) return Unauthorized();
        var element = await _db.Elements.AsNoTracking().Include(e => e.Municipality).FirstOrDefaultAsync(e => e.Code == code);
        if (element is null) return NotFound();
        return Ok(new
        {
            element.Code, element.Name, kind = Labels.Kind(element.Kind), municipality = element.Municipality?.Name,
            element.Udi, element.Pci, element.Pcr, element.SafetyIndex, band = Labels.Band(element.Band),
            lastTreatment = Labels.Treat(element.LastTreatment), lastTreatmentAt = element.LastTreatmentAt
        });
    }

    [AllowAnonymous]
    [HttpGet("kpis")]
    public async Task<IActionResult> Kpis(int? municipalityId)
    {
        if (!await Allowed()) return Unauthorized();
        var vm = await _kpi.Build(municipalityId, null, null, null);
        return Ok(new
        {
            vm.Elements, vm.LengthKm, vm.AreaM2, vm.AvgUdi, vm.Assessed, vm.Poor, vm.PoorPct, vm.Compliance,
            vm.OpenComplaints, vm.OverdueComplaints, vm.OpenOrders, vm.OverdueOrders, vm.SurveyFreshPct, vm.Plan
        });
    }

    [AllowAnonymous]
    [HttpGet("complaints")]
    public async Task<IActionResult> Complaints()
    {
        if (!await Allowed()) return Unauthorized();
        var today = Clock.Today;
        var list = await _db.Complaints.AsNoTracking().Include(c => c.Element).ToListAsync();
        return Ok(list.Select(c => new
        {
            c.Number, c.Title, element = c.Element?.Code, priority = Labels.Priority(c.Priority),
            status = Labels.TicketStatusName(c.Status), c.SlaDays,
            overdue = c.Status != TicketStatus.Closed && c.CreatedAt.Date.AddDays(c.SlaDays) < today
        }));
    }

    [AllowAnonymous]
    [HttpGet("workorders")]
    public async Task<IActionResult> WorkOrders()
    {
        if (!await Allowed()) return Unauthorized();
        var list = await _db.WorkOrders.AsNoTracking().Include(o => o.Element).Include(o => o.Costs).ToListAsync();
        return Ok(list.Select(o => new
        {
            o.Number, o.Title, element = o.Element?.Code, status = Labels.OrderStatusName(o.Status),
            treatment = Labels.Treat(o.Treatment), cost = o.Costs.Sum(c => c.Total), o.ProgressPct, o.Contractor
        }));
    }

    private async Task<bool> Allowed()
    {
        if (User.Identity?.IsAuthenticated == true) return true;
        var provided = Request.Headers["X-Api-Key"].ToString();
        if (string.IsNullOrWhiteSpace(provided)) return false;
        var expected = await _config.Get("api.key", "");
        return !string.IsNullOrEmpty(expected) && provided == expected;
    }
}
