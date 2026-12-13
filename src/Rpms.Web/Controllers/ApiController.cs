using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Rpms.Web.Controllers;

[ApiController]
[Route("api/v1")]
[IgnoreAntiforgeryToken]
[EnableRateLimiting("api")]
public class ApiController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly KpiService _kpi;
    private readonly AppConfig _config;
    private readonly IConfiguration _configuration;

    public ApiController(AppDbContext db, KpiService kpi, AppConfig config, IConfiguration configuration)
    {
        _db = db;
        _kpi = kpi;
        _config = config;
        _configuration = configuration;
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
    public async Task<IActionResult> Elements(int? municipalityId, ElementKind? kind, int page = 1, int pageSize = ApiPaging.DefaultSize)
    {
        if (!await Allowed()) return ApiUnauthorized();
        var window = ApiPaging.Normalize(page, pageSize);
        var filtered = _db.Elements.AsNoTracking()
            .Where(e => municipalityId == null || e.MunicipalityId == municipalityId)
            .Where(e => kind == null || e.Kind == kind);
        var total = await filtered.CountAsync();
        var list = await filtered
            .OrderBy(e => e.Code)
            .Skip((window.Page - 1) * window.Size)
            .Take(window.Size)
            .Select(e => new { e.Code, e.Name, kind = e.Kind.ToString(), municipality = e.Municipality!.Name, e.AreaM2, e.LengthKm, udi = e.Udi, pci = e.Pci, pcr = e.Pcr, band = e.Band.ToString(), e.Lat, e.Lng })
            .ToListAsync();
        WritePage(window, total);
        return Ok(list);
    }

    [AllowAnonymous]
    [HttpGet("elements/{code}")]
    public async Task<IActionResult> Element(string code)
    {
        if (!await Allowed()) return ApiUnauthorized();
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
        if (!await Allowed()) return ApiUnauthorized();
        var vm = await _kpi.Build(municipalityId, null, null, null);
        return Ok(new
        {
            vm.Elements, vm.LengthKm, vm.AreaM2, vm.AvgUdi, vm.Assessed, vm.Poor, vm.PoorPct, vm.Compliance,
            vm.OpenComplaints, vm.OverdueComplaints, vm.OpenOrders, vm.OverdueOrders, vm.SurveyFreshPct, vm.Plan
        });
    }

    [AllowAnonymous]
    [HttpGet("complaints")]
    public async Task<IActionResult> Complaints(int page = 1, int pageSize = ApiPaging.DefaultSize)
    {
        if (!await Allowed()) return ApiUnauthorized();
        var window = ApiPaging.Normalize(page, pageSize);
        var today = Clock.Today;
        var filtered = _db.Complaints.AsNoTracking().Include(c => c.Element);
        var total = await filtered.CountAsync();
        var list = await filtered
            .OrderBy(c => c.Number)
            .Skip((window.Page - 1) * window.Size)
            .Take(window.Size)
            .ToListAsync();
        WritePage(window, total);
        return Ok(list.Select(c => new
        {
            c.Number, c.Title, element = c.Element?.Code, priority = Labels.Priority(c.Priority),
            status = Labels.TicketStatusName(c.Status), c.SlaDays,
            overdue = c.Status != TicketStatus.Closed && c.CreatedAt.Date.AddDays(c.SlaDays) < today
        }));
    }

    [AllowAnonymous]
    [HttpGet("workorders")]
    public async Task<IActionResult> WorkOrders(int page = 1, int pageSize = ApiPaging.DefaultSize)
    {
        if (!await Allowed()) return ApiUnauthorized();
        var window = ApiPaging.Normalize(page, pageSize);
        var ids = await _db.WorkOrders.AsNoTracking()
            .OrderBy(o => o.Number)
            .Skip((window.Page - 1) * window.Size)
            .Take(window.Size)
            .Select(o => o.Id)
            .ToListAsync();
        var total = await _db.WorkOrders.CountAsync();
        var rows = await _db.WorkOrders.AsNoTracking()
            .Include(o => o.Element)
            .Include(o => o.Costs)
            .Where(o => ids.Contains(o.Id))
            .ToListAsync();
        var ordered = ids.Select(id => rows.First(o => o.Id == id)).ToList();
        WritePage(window, total);
        return Ok(ordered.Select(o => new
        {
            o.Number, o.Title, element = o.Element?.Code, status = Labels.OrderStatusName(o.Status),
            treatment = Labels.Treat(o.Treatment), cost = o.Costs.Sum(c => c.Total), o.ProgressPct, o.Contractor
        }));
    }

    private async Task<bool> Allowed()
    {
        if (User.Identity?.IsAuthenticated == true) return true;
        var provided = Request.Headers["X-Api-Key"].ToString();
        if (string.IsNullOrEmpty(provided)) return false;
        if (ApiKeys.MatchesConfigured(provided, _configuration["Security:ApiKey"])) return true;
        var stored = await _config.Get(ApiKeys.SettingKey, "");
        return ApiKeys.MatchesStored(provided, stored);
    }

    private IActionResult ApiUnauthorized() => Unauthorized(new { error = "unauthorized" });

    private void WritePage((int Page, int Size) window, int total)
    {
        Response.Headers["X-Page"] = window.Page.ToString(CultureInfo.InvariantCulture);
        Response.Headers["X-Page-Size"] = window.Size.ToString(CultureInfo.InvariantCulture);
        Response.Headers["X-Total-Count"] = total.ToString(CultureInfo.InvariantCulture);
    }
}
