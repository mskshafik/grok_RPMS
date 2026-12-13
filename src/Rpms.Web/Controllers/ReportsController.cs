using Microsoft.AspNetCore.Mvc;

namespace Rpms.Web.Controllers;

public class ReportsController : Controller
{
    private readonly AppDbContext _db;
    private readonly AppConfig _config;
    public ReportsController(AppDbContext db, AppConfig config) { _db = db; _config = config; }

    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "التقارير";
        ViewData["Nav"] = "reports";
        ViewBag.Org = await _config.Get("org.name", "إدارة الطرق والمحاور");
        return View();
    }

    public Task<IActionResult> Recommendation(int? m, bool export = false) =>
        Run("recommendation", "توصية الصيانة", "ما الذي يجب صيانته أولاً، وبأي معالجة، وبكم؟", m, export, async mun =>
        {
            var prices = await _config.Prices();
            var elements = await _db.Elements.AsNoTracking().Include(e => e.Municipality)
                .Where(e => e.Udi != null && (mun == null || e.MunicipalityId == mun)).ToListAsync();
            var rows = elements.Select(e => new { e, Treat = TreatMatrix.Suggest(e.Udi) })
                .Where(x => x.Treat != TreatKind.Monitor)
                .Select(x =>
                {
                    decimal price = prices.TryGetValue(x.Treat, out var p) ? p : 0;
                    return new { x.e, x.Treat, Cost = Math.Round(x.e.AreaM2 * price, 0), Priority = TreatMatrix.Priority(x.e.Udi ?? 0, x.e.Class, x.e.AreaM2), price };
                })
                .OrderByDescending(x => x.Priority)
                .Select(x => (IReadOnlyList<string>)new[] { x.e.Code, x.e.Name, x.e.Municipality?.Name ?? "", Fmt.N1(x.e.Udi ?? 0), Labels.Treat(x.Treat), Fmt.N0(x.e.AreaM2), Fmt.Money(x.price), Fmt.Money(x.Cost), Fmt.N1(x.Priority) })
                .ToList();
            return (new[] { "الرمز", "العنصر", "البلدية", "UDI", "المعالجة", "المساحة", "سعر المتر", "التكلفة", "الأولوية" }, rows);
        });

    public Task<IActionResult> ByMunicipality(bool export = false) =>
        Run("municipality", "الحالة حسب البلدية", "أي البلديات أسوأ حالاً وأيها أفضل؟", null, export, async _ =>
        {
            var elements = await _db.Elements.AsNoTracking().Include(e => e.Municipality).ToListAsync();
            var rows = elements.GroupBy(e => e.Municipality?.Name ?? "—").Select(g =>
            {
                var assessed = g.Where(e => e.Udi != null && e.AreaM2 > 0).ToList();
                decimal avg = assessed.Count == 0 ? 0 : assessed.Sum(e => e.Udi!.Value * e.AreaM2) / assessed.Sum(e => e.AreaM2);
                return new { Name = g.Key, Count = g.Count(), Avg = avg, Poor = g.Count(e => e.Band == CondBand.Poor), Area = g.Sum(e => e.AreaM2) };
            }).OrderBy(x => x.Avg).Select(x => (IReadOnlyList<string>)new[] { x.Name, x.Count.ToString(), Fmt.N1(x.Avg), x.Poor.ToString(), Fmt.N0(x.Area) }).ToList();
            return (new[] { "البلدية", "العناصر", "متوسط UDI", "الضعيفة", "المساحة م²" }, rows);
        });

    public Task<IActionResult> Executed(int? m, bool export = false) =>
        Run("executed", "الصيانة المنفذة", "كم نُفذ من صيانة، مساحةً وعدداً، وبأي تكلفة؟", m, export, async mun =>
        {
            var orders = await _db.WorkOrders.AsNoTracking().Include(o => o.Element).ThenInclude(e => e!.Municipality).Include(o => o.Costs)
                .Where(o => o.Status == OrderStatus.Completed).ToListAsync();
            if (mun is int id) orders = orders.Where(o => o.Element?.MunicipalityId == id).ToList();
            var rows = orders.OrderByDescending(o => o.CompletedAt).Select(o => (IReadOnlyList<string>)new[]
            {
                o.Number, o.Element?.Code ?? "", o.Element?.Municipality?.Name ?? "", Labels.Treat(o.Treatment),
                Fmt.N0(o.ExecutedArea), Fmt.Money(o.Costs.Sum(c => c.Total)), o.Contractor, o.CompletedAt is null ? "" : Fmt.Date(o.CompletedAt.Value)
            }).ToList();
            return (new[] { "الأمر", "العنصر", "البلدية", "المعالجة", "المساحة المنفذة", "التكلفة", "المقاول", "الإكمال" }, rows);
        });

    public Task<IActionResult> History(string? code, bool export = false) =>
        Run("history", "السجل التاريخي", "ما الذي نُفذ على كل عنصر؟", null, export, async _ =>
        {
            var orders = await _db.WorkOrders.AsNoTracking().Include(o => o.Element).Include(o => o.Costs).OrderBy(o => o.Element!.Code).ThenByDescending(o => o.CreatedAt).ToListAsync();
            if (!string.IsNullOrWhiteSpace(code)) orders = orders.Where(o => ArabicText.Contains(o.Element?.Code, code) || ArabicText.Contains(o.Element?.Name, code)).ToList();
            var rows = orders.Select(o => (IReadOnlyList<string>)new[]
            {
                o.Element?.Code ?? "", o.Element?.Name ?? "", o.Number, Labels.OrderStatusName(o.Status), Labels.Treat(o.Treatment),
                Labels.OrderSourceName(o.Source), Fmt.Money(o.Costs.Sum(c => c.Total)), Fmt.DateShort(o.CreatedAt)
            }).ToList();
            return (new[] { "الرمز", "العنصر", "الأمر", "الحالة", "المعالجة", "المصدر", "التكلفة", "التاريخ" }, rows);
        });

    public Task<IActionResult> Contracts(bool export = false) =>
        Run("contracts", "العقود والمقاولون", "أي العقود والمقاولين نفذوا الحصة الأكبر؟", null, export, async _ =>
        {
            var contracts = await _db.Contracts.AsNoTracking().ToListAsync();
            var orders = await _db.WorkOrders.AsNoTracking().Include(o => o.Costs).ToListAsync();
            var rows = contracts.Select(c =>
            {
                var mine = orders.Where(o => o.ContractId == c.Id).ToList();
                return new { c, Orders = mine.Count, Done = mine.Count(o => o.Status == OrderStatus.Completed), Cost = mine.SelectMany(o => o.Costs).Sum(x => x.Total) };
            }).OrderByDescending(x => x.Cost).Select(x => (IReadOnlyList<string>)new[]
            {
                x.c.Number, x.c.Contractor, x.c.Title, Fmt.Money(x.c.Value), x.Orders.ToString(), x.Done.ToString(), Fmt.Money(x.Cost), Fmt.Date(x.c.EndDate)
            }).ToList();
            return (new[] { "العقد", "المقاول", "العنوان", "قيمة العقد", "الأوامر", "المكتمل", "تكلفة التنفيذ", "النهاية" }, rows);
        });

    public Task<IActionResult> Complaints(int? m, bool export = false) =>
        Run("complaints", "البلاغات", "كم بلاغاً وصل، وكم أُغلق ضمن المهلة؟", m, export, async mun =>
        {
            var list = await _db.Complaints.AsNoTracking().Include(c => c.Element).ThenInclude(e => e!.Municipality).ToListAsync();
            if (mun is int id) list = list.Where(c => c.Element?.MunicipalityId == id).ToList();
            var rows = list.OrderByDescending(c => c.CreatedAt).Select(c =>
            {
                bool onTime = c.Status == TicketStatus.Closed && c.ClosedAt != null && c.ClosedAt.Value.Date <= c.CreatedAt.Date.AddDays(c.SlaDays);
                return (IReadOnlyList<string>)new[]
                {
                    c.Number, c.Title, c.Element?.Code ?? "", Labels.Priority(c.Priority), Labels.TicketStatusName(c.Status),
                    c.SlaDays.ToString(), onTime ? "ضمن المهلة" : c.Status == TicketStatus.Closed ? "خارج المهلة" : "قائم",
                    Fmt.DateShort(c.CreatedAt)
                };
            }).ToList();
            return (new[] { "الرقم", "العنوان", "العنصر", "الأولوية", "الحالة", "المهلة", "الالتزام", "التاريخ" }, rows);
        });

    private async Task<IActionResult> Run(string key, string title, string question, int? m, bool export, Func<int?, Task<(string[] Headers, List<IReadOnlyList<string>> Rows)>> build)
    {
        var built = await build(m);
        if (export)
        {
            var bytes = CsvFile.Make(built.Headers, built.Rows.Select(r => r.Select(c => (string?)c)));
            return File(bytes, "text/csv", key + ".csv");
        }
        ViewData["Title"] = title;
        ViewData["Nav"] = "reports";
        ViewBag.Org = await _config.Get("org.name", "إدارة الطرق والمحاور");
        ViewBag.Munis = await _db.Municipalities.AsNoTracking().OrderBy(x => x.Name).ToListAsync();
        ViewBag.M = m;
        return View("Report", new ReportVm { Key = key, Title = title, Question = question, Headers = built.Headers.ToList(), Rows = built.Rows.Select(r => r.ToList()).ToList() });
    }
}
