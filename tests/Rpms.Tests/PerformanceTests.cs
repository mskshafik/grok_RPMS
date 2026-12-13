using System.Data.Common;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Caching.Memory;
using Rpms.Domain;
using Rpms.Infrastructure.Data;
using Rpms.Web.Controllers;
using Rpms.Web.Models;
using Rpms.Web.Services;
using Xunit;

namespace Rpms.Tests;

public class PerformanceTests
{
    [Fact]
    public async Task Element_pages_filter_in_sql_and_do_not_read_geojson()
    {
        await using var db = SeedNetwork();
        const string payload = "GEOJSON-PAYLOAD-SHOULD-NOT-BE-SELECTED";
        foreach (var element in db.Elements)
            element.GeoJson = payload;
        db.SaveChanges();

        var pageSql = ElementFilters.SelectRows(ElementFilters.Query(db, new ElementQuery { P = 2 }))
            .Skip(Pages.ElementPageSize)
            .Take(Pages.ElementPageSize)
            .ToQueryString();
        Assert.DoesNotContain("GeoJson", pageSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("OFFSET", pageSql, StringComparison.OrdinalIgnoreCase);

        var page = await ElementFilters.Page(db, new ElementQuery { P = 2 });
        Assert.Equal(30, page.Pager.Total);
        Assert.Equal(3, page.Pager.Pages);
        Assert.Equal(2, page.Pager.Page);
        Assert.Equal(Pages.ElementPageSize, page.Items.Count);
        Assert.Equal(
            Enumerable.Range(13, 8).Select(n => "E-" + n.ToString("00")).Concat(Enumerable.Range(1, 4).Select(n => "F-" + n.ToString("00"))),
            page.Items.Select(e => e.Code));
        Assert.All(page.Items, e => Assert.Equal("", e.GeoJson));
        Assert.Equal("نمار", page.Items[0].Municipality?.Name);

        var filtered = await ElementFilters.Page(db, new ElementQuery { M = db.Municipalities.Single(m => m.Name == "العريجاء").Id, P = 1 });
        Assert.Equal(10, filtered.Pager.Total);
        Assert.All(filtered.Items, e => Assert.StartsWith("F-", e.Code));

        var exportSql = ElementFilters.SelectRows(ElementFilters.Query(db, new ElementQuery())).ToQueryString();
        Assert.DoesNotContain("GeoJson", exportSql, StringComparison.OrdinalIgnoreCase);
        var exported = await ElementFilters.Load(db, new ElementQuery());
        Assert.Equal(30, exported.Count);
        Assert.All(exported, e => Assert.Equal("", e.GeoJson));

        var search = await ElementFilters.Page(db, new ElementQuery { Q = "الامير", P = 1 });
        Assert.Equal(new[] { "E-01" }, search.Items.Select(e => e.Code));
        var foldedTown = await ElementFilters.Page(db, new ElementQuery { Q = "الروضه", P = 1 }, 20);
        Assert.Equal(20, foldedTown.Pager.Total);

        var recent = await ElementFilters.Page(db, new ElementQuery { Age = "y1", P = 1 }, 50);
        Assert.Equal(new[] { "E-02" }, recent.Items.Select(e => e.Code));
        var older = await ElementFilters.Page(db, new ElementQuery { Age = "y3", P = 1 }, 50);
        Assert.Equal(new[] { "E-03" }, older.Items.Select(e => e.Code));
        var untouched = await ElementFilters.Page(db, new ElementQuery { Age = "none", P = 1 }, 50);
        Assert.Contains(untouched.Items, e => e.Code == "E-04");
        Assert.DoesNotContain(untouched.Items, e => e.Code == "E-02");

        var recommended = await ElementFilters.Page(db, new ElementQuery { Rec = true, P = 1 }, 50);
        Assert.Contains(recommended.Items, e => e.Code == "E-05");
        Assert.DoesNotContain(recommended.Items, e => e.Code == "E-01");

        var pastEnd = await ElementFilters.Page(db, new ElementQuery { P = 99 }, 12);
        Assert.Equal(3, pastEnd.Pager.Page);
        Assert.Equal(6, pastEnd.Items.Count);
    }

    [Fact]
    public async Task Api_elements_page_sets_total_headers_and_keeps_the_item_shape()
    {
        await using var db = SeedNetwork();
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.Name, "tester") }, "test"))
        };
        var controller = new ApiController(db, new KpiService(db, new AppConfig(db), new MemoryCache(new MemoryCacheOptions())), new AppConfig(db))
        {
            ControllerContext = new ControllerContext { HttpContext = http }
        };

        var result = await controller.Elements(null, null, page: 2, pageSize: 10);
        var ok = Assert.IsType<OkObjectResult>(result);
        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(ok.Value));
        Assert.Equal(10, doc.RootElement.GetArrayLength());
        Assert.Equal("E-11", doc.RootElement[0].GetProperty("Code").GetString());
        Assert.Equal("نمار", doc.RootElement[0].GetProperty("municipality").GetString());
        Assert.True(doc.RootElement[0].TryGetProperty("udi", out _));
        Assert.False(doc.RootElement[0].TryGetProperty("GeoJson", out _) || doc.RootElement[0].TryGetProperty("geoJson", out _));
        Assert.Equal("30", http.Response.Headers["X-Total-Count"]);
        Assert.Equal("2", http.Response.Headers["X-Page"]);
        Assert.Equal("10", http.Response.Headers["X-Page-Size"]);

        http.Response.Headers.Clear();
        var capped = await controller.Elements(null, ElementKind.Section, page: 1, pageSize: 5000);
        Assert.IsType<OkObjectResult>(capped);
        Assert.Equal("500", http.Response.Headers["X-Page-Size"]);
        Assert.Equal("20", http.Response.Headers["X-Total-Count"]);
    }

    [Fact]
    public async Task Dashboard_matches_in_memory_kpi_math_and_caches_without_geojson()
    {
        var log = new SqlLog();
        var path = TempDb();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=" + path).AddInterceptors(log).Options;
        try
        {
            await using var db = new AppDbContext(options);
            db.Database.EnsureCreated();
            var today = Clock.Today;
            var north = new Sector { Name = "شمال" };
            var south = new Sector { Name = "جنوب" };
            db.Sectors.AddRange(north, south);
            db.SaveChanges();
            var namar = new Municipality { Name = "نمار", SectorId = north.Id };
            var uraija = new Municipality { Name = "العريجاء", SectorId = south.Id };
            db.Municipalities.AddRange(namar, uraija);
            db.SaveChanges();
            var user = new AppUser { UserName = "admin", FullName = "مدير", PasswordHash = "x", Role = AppRole.Admin, CreatedAt = today };
            db.Users.Add(user);
            db.SaveChanges();

            NetworkElement Element(string code, Municipality muni, Sector sector, ElementKind kind, decimal? udi, decimal area, decimal length, DateTime? survey, DateTime? treated) =>
                new()
                {
                    Code = code,
                    Name = code,
                    Kind = kind,
                    Class = RoadClass.B,
                    Status = OpStatus.Active,
                    MunicipalityId = muni.Id,
                    SectorId = sector.Id,
                    AreaM2 = area,
                    LengthKm = length,
                    Udi = udi,
                    Band = Bands.Of(udi),
                    LastSurveyAt = survey,
                    LastTreatmentAt = treated,
                    GeoJson = new string('G', 4000)
                };

            var a1 = Element("A-01", namar, north, ElementKind.Section, 90, 100, 2, today, today);
            var a2 = Element("A-02", namar, north, ElementKind.Section, 60, 100, 3, today.AddYears(-3), null);
            var a3 = Element("A-03", namar, north, ElementKind.LocalStreet, 40, 50, 1, today, null);
            var a4 = Element("A-04", namar, north, ElementKind.Intersection, null, 20, 0, null, null);
            var b1 = Element("B-01", uraija, south, ElementKind.Section, 50, 80, 4, today, today);
            var b2 = Element("B-02", uraija, south, ElementKind.Region, 100, 10, 8, today, null);
            db.Elements.AddRange(a1, a2, a3, a4, b1, b2);
            db.SaveChanges();

            db.WorkOrders.AddRange(
                new WorkOrder { Number = "WO-1", Title = "منجز", ElementId = a2.Id, Status = OrderStatus.Completed, CompletedAt = today, CreatedAt = today, CreatedByUserId = user.Id },
                new WorkOrder { Number = "WO-2", Title = "متأخر", ElementId = a3.Id, Status = OrderStatus.InProgress, DueAt = today.AddDays(-2), CreatedAt = today, CreatedByUserId = user.Id, Treatment = TreatKind.Patching },
                new WorkOrder { Number = "WO-3", Title = "قادم", ElementId = b1.Id, Status = OrderStatus.Draft, DueAt = today.AddDays(10), CreatedAt = today, CreatedByUserId = user.Id });
            db.Complaints.AddRange(
                new Complaint { Number = "BL-1", Title = "متأخر", ElementId = a1.Id, Status = TicketStatus.New, Priority = TicketPriority.High, CreatedAt = today.AddDays(-10), SlaDays = 3 },
                new Complaint { Number = "BL-2", Title = "مغلق", ElementId = b1.Id, Status = TicketStatus.Closed, CreatedAt = today, SlaDays = 7 });
            db.Inspections.AddRange(
                new Inspection { ElementId = a1.Id, Pci = 90, Band = CondBand.Excellent, InspectedAt = today, SampleAreaM2 = 225 },
                new Inspection { ElementId = a2.Id, Pci = 60, Band = CondBand.Acceptable, InspectedAt = today.AddDays(-30), SampleAreaM2 = 225 });
            db.Schedules.AddRange(
                new PreventiveSchedule { ElementId = a1.Id, Title = "مستحق", NextDue = today.AddDays(-1), IsActive = true },
                new PreventiveSchedule { ElementId = a2.Id, Title = "قريب", NextDue = today.AddDays(10), IsActive = true },
                new PreventiveSchedule { ElementId = b1.Id, Title = "بعيد", NextDue = today.AddDays(40), IsActive = true });
            var contract = new Contract { Number = "C-1", Title = "عقد", Contractor = "مقاول", StartDate = today.AddYears(-1), EndDate = today.AddDays(5), IsClosed = false };
            db.Contracts.Add(contract);
            db.SaveChanges();
            db.Assignments.Add(new Assignment { ContractId = contract.Id, ElementId = a1.Id, StartDate = contract.StartDate, EndDate = contract.EndDate });
            var plan = new AnnualPlan { Year = today.Year, Title = "خطة", TotalBudget = 1000 };
            db.Plans.Add(plan);
            db.SaveChanges();
            db.PlanItems.AddRange(
                new PlanItem { PlanId = plan.Id, ElementId = a1.Id, Status = ItemStatus.Approved, Cost = 200, CreatedByUserId = user.Id, CreatedAt = today },
                new PlanItem { PlanId = plan.Id, ElementId = a2.Id, Status = ItemStatus.Proposed, Cost = 50, CreatedByUserId = user.Id, CreatedAt = today },
                new PlanItem { PlanId = plan.Id, ElementId = b1.Id, Status = ItemStatus.Executed, Cost = 80, CreatedByUserId = user.Id, CreatedAt = today });
            db.SaveChanges();

            var cache = new MemoryCache(new MemoryCacheOptions());
            var kpi = new KpiService(db, new AppConfig(db), cache);
            log.Commands.Clear();
            var actual = await kpi.Build(null, null, null, null);
            Assert.DoesNotContain(log.Commands, sql => sql.Contains("GeoJson", StringComparison.OrdinalIgnoreCase));

            var elements = db.Elements.AsNoTracking().Include(e => e.Municipality).Include(e => e.Sector).ToList();
            var orders = db.WorkOrders.AsNoTracking().ToList();
            var complaints = db.Complaints.AsNoTracking().ToList();
            var schedules = db.Schedules.AsNoTracking().Include(s => s.Element).ToList();
            var expected = Expect(elements, orders, complaints, schedules, inspections7: 1, planBudget: 1000, planItems: db.PlanItems.AsNoTracking().ToList(), staleMonths: 24);
            AssertSame(expected, actual);
            Assert.Contains(actual.Alerts, a => a.Url == "/Contracts");

            var namarOnly = await kpi.Build(namar.Id, null, null, null);
            var namarElements = elements.Where(e => e.MunicipalityId == namar.Id).ToList();
            var namarIds = namarElements.Select(e => e.Id).ToHashSet();
            var namarExpected = Expect(
                namarElements,
                orders.Where(o => namarIds.Contains(o.ElementId)).ToList(),
                complaints.Where(c => namarIds.Contains(c.ElementId)).ToList(),
                schedules.Where(s => namarIds.Contains(s.ElementId)).ToList(),
                inspections7: 1,
                planBudget: 1000,
                planItems: db.PlanItems.AsNoTracking().Where(i => namarIds.Contains(i.ElementId)).ToList(),
                staleMonths: 24);
            AssertSame(namarExpected, namarOnly);
            Assert.Contains(namarOnly.Alerts, a => a.Url == "/Contracts");

            var other = await kpi.Build(uraija.Id, null, null, null);
            Assert.DoesNotContain(other.Alerts, a => a.Url == "/Contracts");

            a1.Udi = 10;
            a1.Band = CondBand.Poor;
            db.SaveChanges();
            var cached = await kpi.Build(null, null, null, null);
            Assert.Equal(actual.AvgUdi, cached.AvgUdi);
            Assert.Equal(actual.Poor, cached.Poor);
            kpi.Invalidate();
            var refreshed = await kpi.Build(null, null, null, null);
            Assert.NotEqual(actual.AvgUdi, refreshed.AvgUdi);
            Assert.True(refreshed.Poor > actual.Poor);
        }
        finally
        {
            TryDelete(path);
        }
    }

    [Fact]
    public async Task Forecast_reads_each_class_rate_once_and_skips_geojson()
    {
        var log = new SqlLog();
        var path = TempDb();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=" + path).AddInterceptors(log).Options;
        try
        {
            await using var db = new AppDbContext(options);
            db.Database.EnsureCreated();
            var sector = new Sector { Name = "قطاع" };
            db.Sectors.Add(sector);
            db.SaveChanges();
            var muni = new Municipality { Name = "نمار", SectorId = sector.Id };
            db.Municipalities.Add(muni);
            db.SaveChanges();
            void Rate(string key, string value) => db.Settings.Add(new SettingEntry { Key = key, Value = value });
            Rate("forecast.rate.A", "1");
            Rate("forecast.rate.B", "2");
            Rate("forecast.rate.C", "3");
            Rate("forecast.rate.D", "4");
            db.UnitPrices.Add(new UnitPrice { Treatment = TreatKind.MillOverlay, Name = "كشط", PricePerM2 = 10, IsActive = true });
            for (int i = 0; i < 5; i++)
            {
                db.Elements.Add(new NetworkElement
                {
                    Code = "A-" + i,
                    Name = "أ",
                    Kind = ElementKind.Section,
                    Class = RoadClass.A,
                    Status = OpStatus.Active,
                    MunicipalityId = muni.Id,
                    SectorId = sector.Id,
                    Udi = 80,
                    AreaM2 = 100,
                    Band = CondBand.Good,
                    GeoJson = new string('G', 2000)
                });
            }
            for (int i = 0; i < 3; i++)
            {
                db.Elements.Add(new NetworkElement
                {
                    Code = "B-" + i,
                    Name = "ب",
                    Kind = ElementKind.Section,
                    Class = RoadClass.B,
                    Status = OpStatus.Active,
                    MunicipalityId = muni.Id,
                    SectorId = sector.Id,
                    Udi = 60,
                    AreaM2 = 200,
                    Band = CondBand.Acceptable,
                    GeoJson = new string('G', 2000)
                });
            }
            db.Elements.Add(new NetworkElement
            {
                Code = "OFF",
                Name = "متوقف",
                Class = RoadClass.A,
                Status = OpStatus.Inactive,
                MunicipalityId = muni.Id,
                SectorId = sector.Id,
                Udi = 10,
                AreaM2 = 999,
                GeoJson = "off"
            });
            db.SaveChanges();

            log.Commands.Clear();
            var forecast = await new ForecastService(db, new AppConfig(db)).Build("none");
            int settings = log.Commands.Count(sql => sql.Contains("Settings", StringComparison.OrdinalIgnoreCase));
            Assert.InRange(settings, 1, 4);
            Assert.True(settings < 8, "Rate was read once per element (" + settings + " settings commands).");
            Assert.DoesNotContain(log.Commands, sql => sql.Contains("GeoJson", StringComparison.OrdinalIgnoreCase));
            Assert.Equal(69.1m, forecast.AvgNow);
            Assert.Equal(53.6m, forecast.NoneAvg10);
            Assert.Equal(8, forecast.Years[0].Excellent + forecast.Years[0].Good + forecast.Years[0].Acceptable + forecast.Years[0].Poor);
            Assert.Equal(3, forecast.Risks.Count);
            Assert.All(forecast.Risks, risk => Assert.StartsWith("B-", risk.Code));
            Assert.Equal("نمار", forecast.Risks[0].Municipality);
        }
        finally
        {
            TryDelete(path);
        }
    }

    static AppDbContext SeedNetwork()
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=" + TempDb()).Options);
        db.Database.EnsureCreated();
        var sector = new Sector { Name = "الوسط" };
        db.Sectors.Add(sector);
        db.SaveChanges();
        var namar = new Municipality { Name = "نمار", SectorId = sector.Id };
        var uraija = new Municipality { Name = "العريجاء", SectorId = sector.Id };
        db.Municipalities.AddRange(namar, uraija);
        db.SaveChanges();
        var district = new District { Name = "الروضة", MunicipalityId = namar.Id };
        db.Districts.Add(district);
        db.SaveChanges();
        var today = Clock.Today;
        for (int i = 1; i <= 20; i++)
        {
            db.Elements.Add(new NetworkElement
            {
                Code = "E-" + i.ToString("00"),
                Name = i == 1 ? "طريق الأمير" : "مقطع " + i,
                Kind = ElementKind.Section,
                Class = RoadClass.C,
                Status = OpStatus.Active,
                MunicipalityId = namar.Id,
                DistrictId = district.Id,
                SectorId = sector.Id,
                AreaM2 = 100,
                Udi = i == 5 ? 60 : 90,
                Band = i == 5 ? CondBand.Acceptable : CondBand.Excellent,
                LastTreatmentAt = i switch
                {
                    2 => today.AddDays(-10),
                    3 => today.AddDays(-400),
                    _ => null
                },
                GeoJson = new string('X', 3000)
            });
        }
        for (int i = 1; i <= 10; i++)
        {
            db.Elements.Add(new NetworkElement
            {
                Code = "F-" + i.ToString("00"),
                Name = "شارع " + i,
                Kind = ElementKind.LocalStreet,
                Class = RoadClass.D,
                Status = OpStatus.Active,
                MunicipalityId = uraija.Id,
                SectorId = sector.Id,
                AreaM2 = 40,
                Udi = 70,
                Band = CondBand.Good,
                GeoJson = new string('Y', 3000)
            });
        }
        db.SaveChanges();
        return db;
    }

    static DashboardVm Expect(
        List<NetworkElement> elements,
        List<WorkOrder> orders,
        List<Complaint> complaints,
        List<PreventiveSchedule> schedules,
        int inspections7,
        decimal planBudget,
        List<PlanItem> planItems,
        int staleMonths)
    {
        var today = Clock.Today;
        int year = today.Year;
        var assessed = elements.Where(e => e.Udi.HasValue && e.AreaM2 > 0).ToList();
        decimal? avg = assessed.Count == 0 ? null : Math.Round(assessed.Sum(e => e.Udi!.Value * e.AreaM2) / assessed.Sum(e => e.AreaM2), 1);
        var due = elements.Where(e => e.Udi.HasValue && e.Udi < 70).Select(e => e.Id).ToHashSet();
        int done = due.Count(id => orders.Any(o => o.ElementId == id && o.Status == OrderStatus.Completed && o.CompletedAt?.Year == year)
            || elements.Any(e => e.Id == id && e.LastTreatmentAt?.Year == year));
        int poor = elements.Count(e => e.Band == CondBand.Poor);
        int fresh = elements.Count(e => e.LastSurveyAt is not null && e.LastSurveyAt.Value.Date >= today.AddMonths(-staleMonths));
        bool approved(PlanItem i) => i.Status is ItemStatus.Approved or ItemStatus.InExecution or ItemStatus.Executed;
        decimal approvedCost = planItems.Where(approved).Sum(i => i.Cost);
        decimal executed = planItems.Where(i => i.Status == ItemStatus.Executed).Sum(i => i.Cost);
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
            Compliance = due.Count == 0 ? 100 : Math.Round(done * 100m / due.Count, 1),
            ComplianceDone = done,
            ComplianceDue = due.Count,
            Poor = poor,
            PoorPct = assessed.Count == 0 ? 0 : Math.Round(poor * 100m / assessed.Count, 1),
            OpenComplaints = complaints.Count(c => c.Status != TicketStatus.Closed),
            OverdueComplaints = complaints.Count(c => c.Status != TicketStatus.Closed && c.CreatedAt.Date.AddDays(c.SlaDays) < today),
            NewComplaints = complaints.Count(c => c.Status == TicketStatus.New),
            OpenOrders = orders.Count(o => o.Status is OrderStatus.Draft or OrderStatus.InProgress),
            OverdueOrders = orders.Count(o => o.Status is OrderStatus.Draft or OrderStatus.InProgress && o.DueAt is not null && o.DueAt.Value.Date < today),
            PreventiveDue = schedules.Count(s => s.NextDue.Date <= today),
            PreventiveSoon = schedules.Count(s => s.NextDue.Date > today && s.NextDue.Date <= today.AddDays(30)),
            Inspections7 = inspections7,
            SurveyFreshPct = elements.Count == 0 ? 0 : Math.Round(fresh * 100m / elements.Count, 1),
            StaleMonths = staleMonths,
            Plan = new PlanSnap
            {
                Year = year,
                Budget = planBudget,
                Approved = approvedCost,
                Proposed = planItems.Where(i => i.Status == ItemStatus.Proposed).Sum(i => i.Cost),
                Executed = executed,
                Remaining = planBudget - approvedCost,
                Ratio = approvedCost <= 0 ? 0 : Math.Round(executed / approvedCost * 100m, 1)
            }
        };
        int known = elements.Count(e => e.Band != CondBand.Unknown);
        vm.Bands = new[] { CondBand.Excellent, CondBand.Good, CondBand.Acceptable, CondBand.Poor }.Select(band =>
        {
            int count = elements.Count(e => e.Band == band);
            return new BandSlice { Band = band, Count = count, Pct = known == 0 ? 0 : Math.Round(count * 100m / known, 1) };
        }).ToList();
        vm.Municipalities = elements.GroupBy(e => new { e.MunicipalityId, Name = e.Municipality?.Name ?? "—" }).Select(g =>
        {
            var rows = g.Where(e => e.Udi.HasValue && e.AreaM2 > 0).ToList();
            return new MuniStat
            {
                Id = g.Key.MunicipalityId,
                Name = g.Key.Name,
                Count = g.Count(),
                Avg = rows.Count == 0 ? null : Math.Round(rows.Sum(e => e.Udi!.Value * e.AreaM2) / rows.Sum(e => e.AreaM2), 1),
                Excellent = g.Count(e => e.Band == CondBand.Excellent),
                Good = g.Count(e => e.Band == CondBand.Good),
                Acceptable = g.Count(e => e.Band == CondBand.Acceptable),
                Poor = g.Count(e => e.Band == CondBand.Poor),
                Assessed = g.Count(e => e.Band != CondBand.Unknown)
            };
        }).OrderBy(m => m.Avg ?? 999).ToList();
        vm.Sectors = elements.GroupBy(e => e.Sector?.Name ?? "—").Select(g =>
        {
            var rows = g.Where(e => e.Udi.HasValue && e.AreaM2 > 0).ToList();
            return new SectorStat
            {
                Name = g.Key,
                Count = g.Count(),
                Avg = rows.Count == 0 ? null : Math.Round(rows.Sum(e => e.Udi!.Value * e.AreaM2) / rows.Sum(e => e.AreaM2), 1)
            };
        }).OrderBy(s => s.Name).ToList();
        vm.Kinds = Enum.GetValues<ElementKind>().Select(kind =>
        {
            var group = elements.Where(e => e.Kind == kind).ToList();
            var rows = group.Where(e => e.Udi.HasValue && e.AreaM2 > 0).ToList();
            return new KindStat
            {
                Name = Labels.Kind(kind),
                Count = group.Count,
                Avg = rows.Count == 0 ? null : Math.Round(rows.Sum(e => e.Udi!.Value * e.AreaM2) / rows.Sum(e => e.AreaM2), 1),
                Unit = kind == ElementKind.Section ? Fmt.N1(group.Sum(e => e.LengthKm)) + " كم" : Fmt.N0(group.Sum(e => e.AreaM2)) + " م²"
            };
        }).ToList();
        return vm;
    }

    static void AssertSame(DashboardVm expected, DashboardVm actual)
    {
        Assert.Equal(expected.Elements, actual.Elements);
        Assert.Equal(expected.LengthKm, actual.LengthKm);
        Assert.Equal(expected.AreaM2, actual.AreaM2);
        Assert.Equal(expected.Sections, actual.Sections);
        Assert.Equal(expected.Intersections, actual.Intersections);
        Assert.Equal(expected.Regions, actual.Regions);
        Assert.Equal(expected.Locals, actual.Locals);
        Assert.Equal(expected.AvgUdi, actual.AvgUdi);
        Assert.Equal(expected.MinUdi, actual.MinUdi);
        Assert.Equal(expected.MaxUdi, actual.MaxUdi);
        Assert.Equal(expected.Assessed, actual.Assessed);
        Assert.Equal(expected.Compliance, actual.Compliance);
        Assert.Equal(expected.ComplianceDone, actual.ComplianceDone);
        Assert.Equal(expected.ComplianceDue, actual.ComplianceDue);
        Assert.Equal(expected.Poor, actual.Poor);
        Assert.Equal(expected.PoorPct, actual.PoorPct);
        Assert.Equal(expected.OpenComplaints, actual.OpenComplaints);
        Assert.Equal(expected.OverdueComplaints, actual.OverdueComplaints);
        Assert.Equal(expected.NewComplaints, actual.NewComplaints);
        Assert.Equal(expected.OpenOrders, actual.OpenOrders);
        Assert.Equal(expected.OverdueOrders, actual.OverdueOrders);
        Assert.Equal(expected.PreventiveDue, actual.PreventiveDue);
        Assert.Equal(expected.PreventiveSoon, actual.PreventiveSoon);
        Assert.Equal(expected.Inspections7, actual.Inspections7);
        Assert.Equal(expected.SurveyFreshPct, actual.SurveyFreshPct);
        Assert.Equal(expected.Plan.Approved, actual.Plan.Approved);
        Assert.Equal(expected.Plan.Proposed, actual.Plan.Proposed);
        Assert.Equal(expected.Plan.Executed, actual.Plan.Executed);
        Assert.Equal(expected.Plan.Remaining, actual.Plan.Remaining);
        Assert.Equal(expected.Plan.Ratio, actual.Plan.Ratio);
        Assert.Equal(expected.Bands.Select(b => (b.Band, b.Count, b.Pct)), actual.Bands.Select(b => (b.Band, b.Count, b.Pct)));
        Assert.Equal(expected.Municipalities.Select(m => (m.Name, m.Count, m.Avg, m.Poor, m.Assessed)), actual.Municipalities.Select(m => (m.Name, m.Count, m.Avg, m.Poor, m.Assessed)));
        Assert.Equal(expected.Sectors.Select(s => (s.Name, s.Count, s.Avg)), actual.Sectors.Select(s => (s.Name, s.Count, s.Avg)));
        Assert.Equal(expected.Kinds.Select(k => (k.Name, k.Count, k.Avg, k.Unit)), actual.Kinds.Select(k => (k.Name, k.Count, k.Avg, k.Unit)));
    }

    static string TempDb() => Path.Combine(Path.GetTempPath(), "rpms-perf-" + Guid.NewGuid().ToString("N") + ".db");

    static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (IOException) { }
    }

    sealed class SqlLog : DbCommandInterceptor
    {
        public List<string> Commands { get; } = new();

        public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
        {
            Commands.Add(command.CommandText);
            return base.ReaderExecuting(command, eventData, result);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Commands.Add(command.CommandText);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
