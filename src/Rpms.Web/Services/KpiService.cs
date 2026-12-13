namespace Rpms.Web.Services;

public class KpiService
{
    private readonly AppDbContext _db;
    private readonly AppConfig _config;
    public KpiService(AppDbContext db, AppConfig config)
    {
        _db = db;
        _config = config;
    }

    public async Task<DashboardVm> Build(int? municipalityId, int? sectorId, ElementKind? kind, OpStatus? status)
    {
        // Keep the element filter as a subquery. A materialized IN list of the full
        // network exceeds SQL Server's 2100-parameter limit.
        IQueryable<NetworkElement> scope = _db.Elements.AsNoTracking();
        if (municipalityId is int muni) scope = scope.Where(e => e.MunicipalityId == muni);
        if (sectorId is int sector) scope = scope.Where(e => e.SectorId == sector);
        if (kind is ElementKind elementKind) scope = scope.Where(e => e.Kind == elementKind);
        if (status is OpStatus op) scope = scope.Where(e => e.Status == op);
        var elements = await ElementFilters.Load(_db, new ElementQuery { M = municipalityId, S = sectorId, K = kind, O = status });
        var ids = elements.Select(e => e.Id).ToHashSet();
        var today = Clock.Today;
        int staleMonths = await _config.Int("survey.staleMonths", 24);
        var complaints = await _db.Complaints.AsNoTracking().Where(c => scope.Select(e => e.Id).Contains(c.ElementId)).ToListAsync();
        var orders = await _db.WorkOrders.AsNoTracking().Include(o => o.Costs).Where(o => scope.Select(e => e.Id).Contains(o.ElementId)).ToListAsync();
        var schedules = await _db.Schedules.AsNoTracking().Include(s => s.Element).Where(s => s.IsActive && scope.Select(e => e.Id).Contains(s.ElementId)).ToListAsync();
        var assets = await _db.Assets.AsNoTracking().Include(a => a.Element).Where(a => scope.Select(e => e.Id).Contains(a.ElementId)).ToListAsync();
        var contracts = await _db.Contracts.AsNoTracking().Include(c => c.Assignments).ToListAsync();
        if (municipalityId is not null || sectorId is not null || kind is not null || status is not null)
        {
            contracts = contracts.Where(c => c.Assignments.Any(a => ids.Contains(a.ElementId))).ToList();
        }
        var batches = await _db.Batches.AsNoTracking().Where(b => b.Status == BatchStatus.InReview || b.Status == BatchStatus.Verified).ToListAsync();
        int year = today.Year;
        var plan = await _db.Plans.AsNoTracking().Include(p => p.Items).FirstOrDefaultAsync(p => p.Year == year);

        var assessed = elements.Where(e => e.Udi.HasValue && e.AreaM2 > 0).ToList();
        decimal? avg = assessed.Count == 0 ? null : Math.Round(assessed.Sum(e => e.Udi!.Value * e.AreaM2) / assessed.Sum(e => e.AreaM2), 1);
        int poor = elements.Count(e => e.Band == CondBand.Poor);
        var due = elements.Where(e => e.Udi.HasValue && e.Udi < 70).Select(e => e.Id).ToHashSet();
        int done = due.Count(id => orders.Any(o => o.ElementId == id && o.Status == OrderStatus.Completed && o.CompletedAt?.Year == year)
            || elements.Any(e => e.Id == id && e.LastTreatmentAt?.Year == year));
        decimal compliance = due.Count == 0 ? 100 : Math.Round(done * 100m / due.Count, 1);

        bool OverdueComplaint(Complaint c) => c.Status != TicketStatus.Closed && c.CreatedAt.Date.AddDays(c.SlaDays) < today;
        bool OpenOrder(WorkOrder o) => o.Status is OrderStatus.Draft or OrderStatus.InProgress;
        bool OverdueOrder(WorkOrder o) => OpenOrder(o) && o.DueAt is not null && o.DueAt.Value.Date < today;

        int overdueComplaints = complaints.Count(OverdueComplaint);
        int newComplaints = complaints.Count(c => c.Status == TicketStatus.New);
        int openComplaints = complaints.Count(c => c.Status != TicketStatus.Closed);
        int openOrders = orders.Count(OpenOrder);
        int overdueOrders = orders.Count(OverdueOrder);
        int preventiveDue = schedules.Count(s => s.NextDue.Date <= today);
        int preventiveSoon = schedules.Count(s => s.NextDue.Date > today && s.NextDue.Date <= today.AddDays(30));
        int inspections7 = await _db.Inspections.CountAsync(i => scope.Select(e => e.Id).Contains(i.ElementId) && i.InspectedAt >= today.AddDays(-7));
        int fresh = elements.Count(e => e.LastSurveyAt is not null && e.LastSurveyAt.Value.Date >= today.AddMonths(-staleMonths));
        decimal freshPct = elements.Count == 0 ? 0 : Math.Round(fresh * 100m / elements.Count, 1);

        var vm = new DashboardVm
        {
            Elements = elements.Count,
            LengthKm = elements.Where(e => e.Kind is ElementKind.Section or ElementKind.LocalStreet).Sum(e => e.LengthKm),
            AreaM2 = elements.Sum(e => e.AreaM2),
            Sections = elements.Count(e => e.Kind == ElementKind.Section),
            Intersections = elements.Count(e => e.Kind == ElementKind.Intersection),
            Regions = elements.Count(e => e.Kind == ElementKind.Region),
            Locals = elements.Count(e => e.Kind == ElementKind.LocalStreet),
            AvgUdi = avg,
            MinUdi = assessed.Count == 0 ? null : assessed.Min(e => e.Udi),
            MaxUdi = assessed.Count == 0 ? null : assessed.Max(e => e.Udi),
            Assessed = assessed.Count,
            Compliance = compliance,
            ComplianceDone = done,
            ComplianceDue = due.Count,
            Poor = poor,
            PoorPct = assessed.Count == 0 ? 0 : Math.Round(poor * 100m / assessed.Count, 1),
            OpenComplaints = openComplaints,
            OverdueComplaints = overdueComplaints,
            NewComplaints = newComplaints,
            OpenOrders = openOrders,
            OverdueOrders = overdueOrders,
            PreventiveDue = preventiveDue,
            PreventiveSoon = preventiveSoon,
            Inspections7 = inspections7,
            SurveyFreshPct = freshPct,
            StaleMonths = staleMonths
        };

        vm.Pulse = BuildPulse(vm);
        vm.Bands = BuildBands(elements);
        vm.Municipalities = BuildMunis(elements);
        vm.Sectors = elements.GroupBy(e => e.Sector?.Name ?? "—").Select(g => new SectorStat
        {
            Name = g.Key,
            Count = g.Count(),
            Avg = Average(g)
        }).OrderBy(s => s.Name).ToList();
        vm.Kinds = Enum.GetValues<ElementKind>().Select(kind =>
        {
            var group = elements.Where(e => e.Kind == kind).ToList();
            return new KindStat
            {
                Name = Labels.Kind(kind),
                Count = group.Count,
                Avg = Average(group),
                Unit = kind == ElementKind.Section ? Fmt.N1(group.Sum(e => e.LengthKm)) + " كم" : Fmt.N0(group.Sum(e => e.AreaM2)) + " م²"
            };
        }).ToList();
        vm.Plan = BuildPlan(plan, ids);
        vm.Alerts = BuildAlerts(orders, contracts, schedules, complaints, assets, batches, today);
        return vm;
    }

    private static string BuildPulse(DashboardVm vm)
    {
        if (vm.OverdueComplaints == 0 && vm.OverdueOrders == 0 && vm.Poor == 0 && vm.PreventiveDue == 0)
            return "نبض الشبكة اليوم: لا بنود عاجلة. المتابعة ضمن المسار الاعتيادي.";
        return $"نبض الشبكة اليوم: {vm.NewComplaints} بلاغات جديدة · {vm.OverdueComplaints} بلاغات تجاوزت المهلة · {vm.OverdueOrders} أوامر متأخرة · {vm.Poor} عناصر ضعيفة يُوصى بصيانتها.";
    }

    private static List<BandSlice> BuildBands(List<NetworkElement> elements)
    {
        int assessed = elements.Count(e => e.Band != CondBand.Unknown);
        BandSlice Slice(CondBand band, string color) 
        {
            int count = elements.Count(e => e.Band == band);
            return new BandSlice
            {
                Band = band,
                Name = Labels.Band(band),
                Count = count,
                Pct = assessed == 0 ? 0 : Math.Round(count * 100m / assessed, 1),
                Color = color
            };
        }
        return new List<BandSlice>
        {
            Slice(CondBand.Excellent, "#16a34a"),
            Slice(CondBand.Good, "#2563eb"),
            Slice(CondBand.Acceptable, "#d97706"),
            Slice(CondBand.Poor, "#dc2626")
        };
    }

    private static List<MuniStat> BuildMunis(List<NetworkElement> elements) =>
        elements.GroupBy(e => new { e.MunicipalityId, Name = e.Municipality?.Name ?? "—" })
            .Select(g =>
            {
                var assessed = g.Where(e => e.Udi.HasValue && e.AreaM2 > 0).ToList();
                return new MuniStat
                {
                    Id = g.Key.MunicipalityId,
                    Name = g.Key.Name,
                    Count = g.Count(),
                    Avg = assessed.Count == 0 ? null : Math.Round(assessed.Sum(e => e.Udi!.Value * e.AreaM2) / assessed.Sum(e => e.AreaM2), 1),
                    Excellent = g.Count(e => e.Band == CondBand.Excellent),
                    Good = g.Count(e => e.Band == CondBand.Good),
                    Acceptable = g.Count(e => e.Band == CondBand.Acceptable),
                    Poor = g.Count(e => e.Band == CondBand.Poor),
                    Assessed = g.Count(e => e.Band != CondBand.Unknown)
                };
            })
            .OrderBy(m => m.Avg ?? 999)
            .ToList();

    private static decimal? Average(IEnumerable<NetworkElement> elements)
    {
        var list = elements.Where(e => e.Udi.HasValue && e.AreaM2 > 0).ToList();
        if (list.Count == 0) return null;
        return Math.Round(list.Sum(e => e.Udi!.Value * e.AreaM2) / list.Sum(e => e.AreaM2), 1);
    }

    private static PlanSnap BuildPlan(AnnualPlan? plan, HashSet<int> ids)
    {
        var snap = new PlanSnap { Year = Clock.Today.Year };
        if (plan is null) return snap;
        var items = plan.Items.Where(i => ids.Contains(i.ElementId)).ToList();
        bool approved(PlanItem i) => i.Status is ItemStatus.Approved or ItemStatus.InExecution or ItemStatus.Executed;
        snap.Year = plan.Year;
        snap.Budget = plan.TotalBudget;
        snap.Approved = items.Where(approved).Sum(i => i.Cost);
        snap.Proposed = items.Where(i => i.Status == ItemStatus.Proposed).Sum(i => i.Cost);
        snap.Executed = items.Where(i => i.Status == ItemStatus.Executed).Sum(i => i.Cost);
        snap.Remaining = plan.TotalBudget - snap.Approved;
        snap.Ratio = snap.Approved <= 0 ? 0 : Math.Round(snap.Executed / snap.Approved * 100m, 1);
        return snap;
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
