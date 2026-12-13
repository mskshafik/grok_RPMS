using Microsoft.Extensions.Caching.Memory;

namespace Rpms.Web.Services;

public class KpiService
{
    public static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(60);
    const string VersionKey = "rpms.kpi.version";

    private readonly AppDbContext _db;
    private readonly AppConfig _config;
    private readonly IMemoryCache _cache;

    public KpiService(AppDbContext db, AppConfig config, IMemoryCache cache)
    {
        _db = db;
        _config = config;
        _cache = cache;
    }

    /// <summary>Drops cached dashboards. The next Build reads SQL again.</summary>
    public void Invalidate()
    {
        long next = (_cache.TryGetValue(VersionKey, out long current) ? current : 0) + 1;
        _cache.Set(VersionKey, next, new MemoryCacheEntryOptions { Priority = CacheItemPriority.NeverRemove });
    }

    public async Task<DashboardVm> Build(int? municipalityId, int? sectorId, ElementKind? kind, OpStatus? status)
    {
        long version = _cache.TryGetValue(VersionKey, out long current) ? current : 0;
        string key = $"rpms.kpi:{version}:{municipalityId}:{sectorId}:{kind}:{status}";
        if (_cache.TryGetValue(key, out DashboardVm? cached) && cached is not null)
            return cached;

        var vm = await BuildUncached(municipalityId, sectorId, kind, status);
        _cache.Set(key, vm, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = CacheDuration });
        return vm;
    }

    async Task<DashboardVm> BuildUncached(int? municipalityId, int? sectorId, ElementKind? kind, OpStatus? status)
    {
        IQueryable<NetworkElement> scope = _db.Elements.AsNoTracking();
        if (municipalityId is int muni) scope = scope.Where(e => e.MunicipalityId == muni);
        if (sectorId is int sector) scope = scope.Where(e => e.SectorId == sector);
        if (kind is ElementKind elementKind) scope = scope.Where(e => e.Kind == elementKind);
        if (status is OpStatus op) scope = scope.Where(e => e.Status == op);

        var today = Clock.Today;
        int year = today.Year;
        int staleMonths = await _config.Int("survey.staleMonths", 24);
        var freshSince = today.AddMonths(-staleMonths);
        bool filtered = municipalityId is not null || sectorId is not null || kind is not null || status is not null;

        var totals = await scope.GroupBy(e => 1).Select(g => new
        {
            Count = g.Count(),
            Area = g.Sum(e => (double)e.AreaM2),
            Length = g.Sum(e => e.Kind == ElementKind.Section || e.Kind == ElementKind.LocalStreet ? (double)e.LengthKm : 0d),
            Sections = g.Count(e => e.Kind == ElementKind.Section),
            Intersections = g.Count(e => e.Kind == ElementKind.Intersection),
            Regions = g.Count(e => e.Kind == ElementKind.Region),
            Locals = g.Count(e => e.Kind == ElementKind.LocalStreet),
            WeightedUdi = g.Sum(e => e.Udi != null && e.AreaM2 > 0 ? (double)e.Udi.Value * (double)e.AreaM2 : 0d),
            WeightedArea = g.Sum(e => e.Udi != null && e.AreaM2 > 0 ? (double)e.AreaM2 : 0d),
            Assessed = g.Count(e => e.Udi != null && e.AreaM2 > 0),
            Poor = g.Count(e => e.Band == CondBand.Poor),
            BandKnown = g.Count(e => e.Band != CondBand.Unknown),
            Excellent = g.Count(e => e.Band == CondBand.Excellent),
            Good = g.Count(e => e.Band == CondBand.Good),
            Acceptable = g.Count(e => e.Band == CondBand.Acceptable),
            Fresh = g.Count(e => e.LastSurveyAt != null && e.LastSurveyAt.Value.Date >= freshSince),
            Due = g.Count(e => e.Udi != null && e.Udi < 70)
        }).FirstOrDefaultAsync();

        int elements = totals?.Count ?? 0;
        int assessed = totals?.Assessed ?? 0;
        int due = totals?.Due ?? 0;
        decimal area = Snap(totals?.Area ?? 0d, 2);
        decimal length = Snap(totals?.Length ?? 0d, 4);
        decimal weightedArea = Snap(totals?.WeightedArea ?? 0d, 2);
        decimal weightedUdi = Snap(totals?.WeightedUdi ?? 0d, 4);
        decimal? avg = weightedArea == 0 ? null : Math.Round(weightedUdi / weightedArea, 1);
        // SQLite cannot ORDER BY decimal. A double key keeps the 0–100 UDI order and the selected value stays decimal.
        decimal? minUdi = assessed == 0
            ? null
            : await scope.Where(e => e.Udi != null && e.AreaM2 > 0).OrderBy(e => (double)e.Udi!).Select(e => e.Udi).FirstOrDefaultAsync();
        decimal? maxUdi = assessed == 0
            ? null
            : await scope.Where(e => e.Udi != null && e.AreaM2 > 0).OrderByDescending(e => (double)e.Udi!).Select(e => e.Udi).FirstOrDefaultAsync();

        int done = due == 0 ? 0 : await scope.CountAsync(e =>
            e.Udi != null && e.Udi < 70 &&
            ((e.LastTreatmentAt != null && e.LastTreatmentAt.Value.Year == year)
             || _db.WorkOrders.Any(o => o.ElementId == e.Id && o.Status == OrderStatus.Completed && o.CompletedAt != null && o.CompletedAt.Value.Year == year)));
        decimal compliance = due == 0 ? 100 : Math.Round(done * 100m / due, 1);
        int poor = totals?.Poor ?? 0;
        int bandKnown = totals?.BandKnown ?? 0;

        var complaints = await _db.Complaints.AsNoTracking()
            .Where(c => scope.Select(e => e.Id).Contains(c.ElementId))
            .Select(c => new Complaint
            {
                Id = c.Id,
                Number = c.Number,
                Title = c.Title,
                Status = c.Status,
                Priority = c.Priority,
                CreatedAt = c.CreatedAt,
                SlaDays = c.SlaDays
            })
            .ToListAsync();
        var orders = await _db.WorkOrders.AsNoTracking()
            .Where(o => scope.Select(e => e.Id).Contains(o.ElementId))
            .Select(o => new WorkOrder
            {
                Id = o.Id,
                Number = o.Number,
                Title = o.Title,
                Status = o.Status,
                Treatment = o.Treatment,
                DueAt = o.DueAt,
                CompletedAt = o.CompletedAt,
                ElementId = o.ElementId
            })
            .ToListAsync();
        var scheduleRows = await _db.Schedules.AsNoTracking()
            .Where(s => s.IsActive && scope.Select(e => e.Id).Contains(s.ElementId))
            .Select(s => new { s.Title, s.NextDue, Code = s.Element != null ? s.Element.Code : "" })
            .ToListAsync();
        var schedules = scheduleRows.Select(s => new PreventiveSchedule
        {
            Title = s.Title,
            NextDue = s.NextDue,
            IsActive = true,
            Element = new NetworkElement { Code = s.Code }
        }).ToList();
        var assets = await _db.Assets.AsNoTracking()
            .Where(a => scope.Select(e => e.Id).Contains(a.ElementId))
            .Select(a => new RoadAsset
            {
                Code = a.Code,
                Name = a.Name,
                Kind = a.Kind,
                LastInspectionAt = a.LastInspectionAt,
                IntervalDays = a.IntervalDays
            })
            .ToListAsync();

        IQueryable<Contract> contractQuery = _db.Contracts.AsNoTracking();
        if (filtered)
            contractQuery = contractQuery.Where(c => c.Assignments.Any(a => scope.Select(e => e.Id).Contains(a.ElementId)));
        var contracts = await contractQuery.Select(c => new Contract
        {
            Number = c.Number,
            Contractor = c.Contractor,
            EndDate = c.EndDate,
            IsClosed = c.IsClosed
        }).ToListAsync();
        var batches = await _db.Batches.AsNoTracking()
            .Where(b => b.Status == BatchStatus.InReview || b.Status == BatchStatus.Verified)
            .ToListAsync();

        bool OverdueComplaint(Complaint c) => c.Status != TicketStatus.Closed && c.CreatedAt.Date.AddDays(c.SlaDays) < today;
        bool OpenOrder(WorkOrder o) => o.Status is OrderStatus.Draft or OrderStatus.InProgress;
        bool OverdueOrder(WorkOrder o) => OpenOrder(o) && o.DueAt is not null && o.DueAt.Value.Date < today;

        int fresh = totals?.Fresh ?? 0;
        var vm = new DashboardVm
        {
            Elements = elements,
            LengthKm = length,
            AreaM2 = area,
            Sections = totals?.Sections ?? 0,
            Intersections = totals?.Intersections ?? 0,
            Regions = totals?.Regions ?? 0,
            Locals = totals?.Locals ?? 0,
            AvgUdi = avg,
            MinUdi = minUdi,
            MaxUdi = maxUdi,
            Assessed = assessed,
            Compliance = compliance,
            ComplianceDone = done,
            ComplianceDue = due,
            Poor = poor,
            PoorPct = assessed == 0 ? 0 : Math.Round(poor * 100m / assessed, 1),
            OpenComplaints = complaints.Count(c => c.Status != TicketStatus.Closed),
            OverdueComplaints = complaints.Count(OverdueComplaint),
            NewComplaints = complaints.Count(c => c.Status == TicketStatus.New),
            OpenOrders = orders.Count(OpenOrder),
            OverdueOrders = orders.Count(OverdueOrder),
            PreventiveDue = schedules.Count(s => s.NextDue.Date <= today),
            PreventiveSoon = schedules.Count(s => s.NextDue.Date > today && s.NextDue.Date <= today.AddDays(30)),
            Inspections7 = await _db.Inspections.CountAsync(i => scope.Select(e => e.Id).Contains(i.ElementId) && i.InspectedAt >= today.AddDays(-7)),
            SurveyFreshPct = elements == 0 ? 0 : Math.Round(fresh * 100m / elements, 1),
            StaleMonths = staleMonths
        };

        vm.Pulse = BuildPulse(vm);
        vm.Bands = BuildBands(totals?.Excellent ?? 0, totals?.Good ?? 0, totals?.Acceptable ?? 0, poor, bandKnown);
        vm.Municipalities = await BuildMunis(scope);
        vm.Sectors = await BuildSectors(scope);
        vm.Kinds = await BuildKinds(scope);
        vm.Plan = await BuildPlan(scope, year);
        vm.Alerts = BuildAlerts(orders, contracts, schedules, complaints, assets, batches, today);
        return vm;
    }

    static decimal Snap(double value, int scale) => Math.Round((decimal)value, scale, MidpointRounding.AwayFromZero);

    static decimal? Weighted(double udiTimesArea, double area) =>
        area == 0 ? null : Math.Round(Snap(udiTimesArea, 4) / Snap(area, 2), 1);

    async Task<List<MuniStat>> BuildMunis(IQueryable<NetworkElement> scope)
    {
        var names = await _db.Municipalities.AsNoTracking().ToDictionaryAsync(m => m.Id, m => m.Name);
        var rows = await scope.GroupBy(e => e.MunicipalityId).Select(g => new
        {
            Id = g.Key,
            Count = g.Count(),
            WUdi = g.Sum(e => e.Udi != null && e.AreaM2 > 0 ? (double)e.Udi.Value * (double)e.AreaM2 : 0d),
            WArea = g.Sum(e => e.Udi != null && e.AreaM2 > 0 ? (double)e.AreaM2 : 0d),
            Excellent = g.Count(e => e.Band == CondBand.Excellent),
            Good = g.Count(e => e.Band == CondBand.Good),
            Acceptable = g.Count(e => e.Band == CondBand.Acceptable),
            Poor = g.Count(e => e.Band == CondBand.Poor),
            Assessed = g.Count(e => e.Band != CondBand.Unknown)
        }).ToListAsync();
        return rows.Select(g => new MuniStat
        {
            Id = g.Id,
            Name = names.TryGetValue(g.Id, out var name) ? name : "—",
            Count = g.Count,
            Avg = Weighted(g.WUdi, g.WArea),
            Excellent = g.Excellent,
            Good = g.Good,
            Acceptable = g.Acceptable,
            Poor = g.Poor,
            Assessed = g.Assessed
        }).OrderBy(m => m.Avg ?? 999).ToList();
    }

    async Task<List<SectorStat>> BuildSectors(IQueryable<NetworkElement> scope)
    {
        var names = await _db.Sectors.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.Name);
        var rows = await scope.GroupBy(e => e.SectorId).Select(g => new
        {
            Id = g.Key,
            Count = g.Count(),
            WUdi = g.Sum(e => e.Udi != null && e.AreaM2 > 0 ? (double)e.Udi.Value * (double)e.AreaM2 : 0d),
            WArea = g.Sum(e => e.Udi != null && e.AreaM2 > 0 ? (double)e.AreaM2 : 0d)
        }).ToListAsync();
        return rows.Select(g => new SectorStat
        {
            Name = names.TryGetValue(g.Id, out var name) ? name : "—",
            Count = g.Count,
            Avg = Weighted(g.WUdi, g.WArea)
        }).OrderBy(s => s.Name).ToList();
    }

    async Task<List<KindStat>> BuildKinds(IQueryable<NetworkElement> scope)
    {
        var rows = await scope.GroupBy(e => e.Kind).Select(g => new
        {
            Kind = g.Key,
            Count = g.Count(),
            WUdi = g.Sum(e => e.Udi != null && e.AreaM2 > 0 ? (double)e.Udi.Value * (double)e.AreaM2 : 0d),
            WArea = g.Sum(e => e.Udi != null && e.AreaM2 > 0 ? (double)e.AreaM2 : 0d),
            Length = g.Sum(e => (double)e.LengthKm),
            Area = g.Sum(e => (double)e.AreaM2)
        }).ToListAsync();
        var byKind = rows.ToDictionary(r => r.Kind);
        return Enum.GetValues<ElementKind>().Select(kind =>
        {
            byKind.TryGetValue(kind, out var group);
            decimal length = Snap(group?.Length ?? 0d, 4);
            decimal area = Snap(group?.Area ?? 0d, 2);
            return new KindStat
            {
                Name = Labels.Kind(kind),
                Count = group?.Count ?? 0,
                Avg = group is null ? null : Weighted(group.WUdi, group.WArea),
                Unit = kind == ElementKind.Section ? Fmt.N1(length) + " كم" : Fmt.N0(area) + " م²"
            };
        }).ToList();
    }

    async Task<PlanSnap> BuildPlan(IQueryable<NetworkElement> scope, int year)
    {
        var snap = new PlanSnap { Year = year };
        var plan = await _db.Plans.AsNoTracking().Where(p => p.Year == year)
            .Select(p => new { p.Id, p.Year, p.TotalBudget })
            .FirstOrDefaultAsync();
        if (plan is null) return snap;
        var items = await _db.PlanItems.AsNoTracking()
            .Where(i => i.PlanId == plan.Id && scope.Select(e => e.Id).Contains(i.ElementId))
            .Select(i => new { i.Status, i.Cost })
            .ToListAsync();
        snap.Year = plan.Year;
        snap.Budget = plan.TotalBudget;
        snap.Approved = items.Where(i => i.Status is ItemStatus.Approved or ItemStatus.InExecution or ItemStatus.Executed).Sum(i => i.Cost);
        snap.Proposed = items.Where(i => i.Status == ItemStatus.Proposed).Sum(i => i.Cost);
        snap.Executed = items.Where(i => i.Status == ItemStatus.Executed).Sum(i => i.Cost);
        snap.Remaining = plan.TotalBudget - snap.Approved;
        snap.Ratio = snap.Approved <= 0 ? 0 : Math.Round(snap.Executed / snap.Approved * 100m, 1);
        return snap;
    }

    private static string BuildPulse(DashboardVm vm)
    {
        if (vm.OverdueComplaints == 0 && vm.OverdueOrders == 0 && vm.Poor == 0 && vm.PreventiveDue == 0)
            return "نبض الشبكة اليوم: لا بنود عاجلة. المتابعة ضمن المسار الاعتيادي.";
        return $"نبض الشبكة اليوم: {vm.NewComplaints} بلاغات جديدة · {vm.OverdueComplaints} بلاغات تجاوزت المهلة · {vm.OverdueOrders} أوامر متأخرة · {vm.Poor} عناصر ضعيفة يُوصى بصيانتها.";
    }

    private static List<BandSlice> BuildBands(int excellent, int good, int acceptable, int poor, int assessed)
    {
        BandSlice Slice(CondBand band, int count, string color) => new()
        {
            Band = band,
            Name = Labels.Band(band),
            Count = count,
            Pct = assessed == 0 ? 0 : Math.Round(count * 100m / assessed, 1),
            Color = color
        };
        return new List<BandSlice>
        {
            Slice(CondBand.Excellent, excellent, "#16a34a"),
            Slice(CondBand.Good, good, "#2563eb"),
            Slice(CondBand.Acceptable, acceptable, "#d97706"),
            Slice(CondBand.Poor, poor, "#dc2626")
        };
    }

    private static List<AlertVm> BuildAlerts(
        List<WorkOrder> orders,
        List<Contract> contracts,
        List<PreventiveSchedule> schedules,
        List<Complaint> complaints,
        List<RoadAsset> assets,
        List<SurveyBatch> batches,
        DateTime today)
    {
        var alerts = new List<AlertVm>();
        foreach (var order in orders.Where(o => (o.Status == OrderStatus.Draft || o.Status == OrderStatus.InProgress) && o.DueAt != null && o.DueAt.Value.Date < today).OrderBy(o => o.DueAt))
        {
            int days = (today - order.DueAt!.Value.Date).Days;
            alerts.Add(new AlertVm
            {
                Level = "bad",
                Title = "أمر صيانة متأخر " + days + " يوماً",
                Body = order.Number + " — " + order.Title,
                Meta = Labels.Treat(order.Treatment),
                Url = "/WorkOrders/Details/" + order.Id
            });
        }
        foreach (var complaint in complaints.Where(c => c.Status != TicketStatus.Closed && c.CreatedAt.Date.AddDays(c.SlaDays) < today).OrderBy(c => c.CreatedAt))
        {
            int late = (today - complaint.CreatedAt.Date.AddDays(complaint.SlaDays)).Days;
            alerts.Add(new AlertVm
            {
                Level = "bad",
                Title = "بلاغ تجاوز المهلة " + late + " يوماً",
                Body = complaint.Number + " — " + complaint.Title,
                Meta = Labels.Priority(complaint.Priority),
                Url = "/Complaints?q=" + Uri.EscapeDataString(complaint.Number)
            });
        }
        foreach (var contract in contracts.Where(c => !c.IsClosed && c.EndDate.Date <= today.AddDays(30)).OrderBy(c => c.EndDate))
        {
            bool expired = contract.EndDate.Date < today;
            alerts.Add(new AlertVm
            {
                Level = expired ? "bad" : "warn",
                Title = expired ? "عقد منتهٍ" : "عقد ينتهي خلال " + (contract.EndDate.Date - today).Days + " يوماً",
                Body = contract.Number + " — " + contract.Contractor,
                Meta = Fmt.Date(contract.EndDate),
                Url = "/Contracts"
            });
        }
        foreach (var schedule in schedules.Where(s => s.NextDue.Date <= today.AddDays(30)).OrderBy(s => s.NextDue))
        {
            bool due = schedule.NextDue.Date <= today;
            alerts.Add(new AlertVm
            {
                Level = due ? "bad" : "warn",
                Title = due ? "صيانة وقائية مستحقة" : "صيانة وقائية خلال " + (schedule.NextDue.Date - today).Days + " يوماً",
                Body = schedule.Title,
                Meta = schedule.Element?.Code ?? "",
                Url = "/Preventive"
            });
        }
        foreach (var asset in assets.Where(a => a.LastInspectionAt is null || a.LastInspectionAt.Value.Date.AddDays(a.IntervalDays) < today).Take(6))
        {
            alerts.Add(new AlertVm
            {
                Level = "warn",
                Title = "أصل تأخر فحصه",
                Body = asset.Code + " — " + asset.Name,
                Meta = Labels.AssetKindName(asset.Kind),
                Url = "/Assets"
            });
        }
        foreach (var batch in batches)
        {
            alerts.Add(new AlertVm
            {
                Level = "info",
                Title = "دفعة مسح بانتظار الاعتماد",
                Body = batch.Number + " — " + batch.Title,
                Meta = batch.ErrorCount + " أخطاء · " + batch.WarningCount + " تنبيهات",
                Url = "/Surveys/Details/" + batch.Id
            });
        }
        return alerts.Take(16).ToList();
    }
}
