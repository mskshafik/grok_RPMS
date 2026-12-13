using System.Text.Json;
using System.Text.RegularExpressions;

namespace Rpms.Web.Services;

public class AssistantService
{
    public const int DailyLimit = 30;
    private readonly AppDbContext _db;
    private readonly AppConfig _config;
    private readonly ForecastService _forecast;

    public AssistantService(AppDbContext db, AppConfig config, ForecastService forecast)
    {
        _db = db;
        _config = config;
        _forecast = forecast;
    }

    public async Task<AssistantVm> Ask(int userId, string question)
    {
        var today = Clock.Today;
        int used = await _db.AiLogs.CountAsync(l => l.UserId == userId && l.At >= today);
        if (used >= DailyLimit)
        {
            return new AssistantVm
            {
                Limited = true,
                Text = "بلغت حد الأسئلة اليومي (" + DailyLimit + "). يُستأنف العداد غداً، وكل سؤال يبقى مسجّلاً في سجل النشاط."
            };
        }

        var reply = await Answer(question);
        _db.AiLogs.Add(new AiLog
        {
            UserId = userId,
            Question = question.Trim(),
            Answer = reply.Text,
            TableJson = reply.Headers.Count == 0 ? "" : JsonSerializer.Serialize(new { reply.Headers, reply.Rows }),
            At = Clock.Now
        });
        await _db.SaveChangesAsync();
        return reply;
    }

    private async Task<AssistantVm> Answer(string question)
    {
        var raw = question.Trim();
        var q = ArabicText.Norm(raw);
        bool Has(params string[] words) => words.Any(w => q.Contains(ArabicText.Norm(w), StringComparison.Ordinal));
        var municipalities = await _db.Municipalities.AsNoTracking().Include(m => m.Sector).ToListAsync();
        var muni = municipalities.FirstOrDefault(m => q.Contains(ArabicText.Norm(m.Name), StringComparison.Ordinal));

        if (raw.Length < 2 || Has("مساعدة", "ماذا تستطيع", "كيف اسأل", "الاوامر"))
            return Text("أقرأ بيانات النظام الحية فقط، ولا أعدّل شيئاً ولا أطلع على اسم المبلّغ أو هاتفه. اسأل مثلاً: «ما مساحة الشبكة؟»، «أي البلديات أسوأ حالاً؟»، «كم بلاغاً متأخراً الآن؟»، أو «ما حالة R-0005 وآخر صيانة له؟».");

        var codeMatch = Regex.Match(raw, @"(?i)\b(DEMO-\d+|INT-\d+|LS-\d+|R-\d+|Z-\d+)\b");
        if (codeMatch.Success || Has("حالة هذا", "آخر صيانة", "تفاصيل العنصر"))
        {
            if (!codeMatch.Success)
                return Text("اذكر رمز العنصر في السؤال، مثل DEMO-01 أو R-0005.");
            var code = codeMatch.Value.ToUpperInvariant();
            var element = await _db.Elements.AsNoTracking().Include(e => e.Municipality).Include(e => e.District)
                .FirstOrDefaultAsync(e => e.Code.ToUpper() == code);
            if (element is null) return Text("لا يوجد عنصر بالرمز " + code + ".");
            var vm = Text($"{element.Code} — {element.Name}. الحالة {Fmt.N1(element.Udi ?? 0)} ({Labels.Band(element.Band)}) من مصدر {Labels.Source(element.Source)}. آخر معالجة: {Labels.Maintenance(element)}.");
            vm.Headers = new() { "البند", "القيمة" };
            vm.Rows = new()
            {
                new() { "النوع", Labels.Kind(element.Kind) },
                new() { "البلدية", element.Municipality?.Name ?? "—" },
                new() { "الحي", element.District?.Name ?? "—" },
                new() { "التصنيف", element.Class.ToString() },
                new() { "المساحة م²", Fmt.N0(element.AreaM2) },
                new() { "UDI", element.Udi?.ToString("N1") ?? "—" },
                new() { "PCI", element.Pci?.ToString("N1") ?? "—" },
                new() { "PCR", element.Pcr?.ToString("N1") ?? "—" },
                new() { "السلامة", element.SafetyIndex?.ToString("N1") ?? "—" },
                new() { "آخر صيانة", Labels.Maintenance(element) }
            };
            return vm;
        }

        if (Has("أسوأ", "اسوا", "أعلى نسبة", "اعلى نسبه", "أكثر ضعفا", "اي بلدية", "أي بلدية"))
        {
            var rows = await MunicipalityRatios();
            if (rows.Count == 0) return Text("لا توجد عناصر مقيّمة للمقارنة.");
            var worst = rows[0];
            var vm = Text($"أعلى نسبة عناصر ضعيفة في بلدية {worst.Name}: {Fmt.Pct(worst.Ratio)} ({worst.Poor} من {worst.Assessed}). المتوسط المرجّح {Fmt.N1(worst.Avg)}.");
            vm.Headers = new() { "البلدية", "الضعيفة", "المقيّمة", "النسبة", "المتوسط" };
            vm.Rows = rows.Select(r => new List<string> { r.Name, r.Poor.ToString(), r.Assessed.ToString(), Fmt.Pct(r.Ratio), Fmt.N1(r.Avg) }).ToList();
            return vm;
        }

        if (Has("مساحة كل حالة", "توزيع الحالة", "حسب الحالة"))
        {
            var elements = await Filtered(muni?.Id);
            var assessed = elements.Where(e => e.Band != CondBand.Unknown).ToList();
            decimal totalArea = assessed.Sum(e => e.AreaM2);
            var vm = Text(muni is null
                ? "توزيع مساحة الشبكة حسب الحالة على مستوى كل البلديات."
                : $"توزيع المساحة في بلدية {muni.Name}.");
            vm.Headers = new() { "الحالة", "العدد", "المساحة م²", "النسبة" };
            vm.Rows = new[] { CondBand.Excellent, CondBand.Good, CondBand.Acceptable, CondBand.Poor }.Select(band =>
            {
                var group = assessed.Where(e => e.Band == band).ToList();
                decimal area = group.Sum(e => e.AreaM2);
                decimal pct = totalArea <= 0 ? 0 : Math.Round(area * 100m / totalArea, 1);
                return new List<string> { Labels.Band(band), group.Count.ToString(), Fmt.N0(area), Fmt.Pct(pct) };
            }).ToList();
            return vm;
        }

        if (Has("بلاغ", "البلاغات") && Has("متأخر", "متاخر", "المهلة", "مفتوح", "كم"))
        {
            var today = Clock.Today;
            var complaints = await _db.Complaints.AsNoTracking().Include(c => c.Element).ToListAsync();
            if (muni is not null) complaints = complaints.Where(c => c.Element?.MunicipalityId == muni.Id).ToList();
            int overdue = complaints.Count(c => c.Status != TicketStatus.Closed && c.CreatedAt.Date.AddDays(c.SlaDays) < today);
            int open = complaints.Count(c => c.Status != TicketStatus.Closed);
            var orders = await _db.WorkOrders.AsNoTracking().Include(o => o.Costs).Include(o => o.Element).ToListAsync();
            if (muni is not null) orders = orders.Where(o => o.Element?.MunicipalityId == muni.Id).ToList();
            var lateOrders = orders.Where(o => (o.Status == OrderStatus.Draft || o.Status == OrderStatus.InProgress) && o.DueAt != null && o.DueAt.Value.Date < today).ToList();
            decimal cost = lateOrders.SelectMany(o => o.Costs).Sum(c => c.Total);
            return Text($"البلاغات المفتوحة {open}، والمتجاوزة للمهلة {overdue}. الأوامر المتأخرة {lateOrders.Count} بتكلفة مسجّلة {Fmt.Money(cost)}. لا تُعرض أسماء المبلّغين ولا هواتفهم.");
        }

        if (Has("مساحة الشبكة", "مساحة الشبكه", "كم مساحة", "طول الشبكة", "طول الشبكه"))
        {
            var elements = await Filtered(muni?.Id);
            decimal area = elements.Sum(e => e.AreaM2);
            decimal len = elements.Where(e => e.Kind is ElementKind.Section or ElementKind.LocalStreet).Sum(e => e.LengthKm);
            var vm = Text(muni is null
                ? $"مساحة الشبكة الحالية {Fmt.N0(area)} م²، وطول المحاور والشوارع {Fmt.N1(len)} كم عبر {elements.Count} عنصراً."
                : $"في بلدية {muni.Name}: المساحة {Fmt.N0(area)} م² والطول {Fmt.N1(len)} كم.");
            vm.Headers = new() { "النوع", "العدد", "المساحة م²" };
            vm.Rows = Enum.GetValues<ElementKind>().Select(kind =>
            {
                var group = elements.Where(e => e.Kind == kind).ToList();
                return new List<string> { Labels.KindPlural(kind), group.Count.ToString(), Fmt.N0(group.Sum(e => e.AreaM2)) };
            }).ToList();
            return vm;
        }

        if (Has("ضعيف", "ضعيفة") && Has("مقطع", "كم", "عدد", "عناصر"))
        {
            var elements = await Filtered(muni?.Id);
            var weak = elements.Where(e => e.Band == CondBand.Poor).ToList();
            var sections = weak.Where(e => e.Kind == ElementKind.Section).ToList();
            var scope = muni is null ? "الشبكة" : "بلدية " + muni.Name;
            var vm = Text($"في {scope} يوجد {sections.Count} مقطعاً ضعيفاً، و{weak.Count} عنصراً ضعيفاً من كل الأنواع.");
            vm.Headers = new() { "الرمز", "الاسم", "UDI", "المساحة م²" };
            vm.Rows = sections.OrderBy(e => e.Udi).Take(12).Select(e => new List<string> { e.Code, e.Name, Fmt.N1(e.Udi ?? 0), Fmt.N0(e.AreaM2) }).ToList();
            return vm;
        }

        if (Has("ميزانية", "الخطة", "المعتمد", "المنفذ"))
        {
            int year = Clock.Today.Year;
            var plan = await _db.Plans.AsNoTracking().Include(p => p.Items).FirstOrDefaultAsync(p => p.Year == year);
            if (plan is null) return Text("لا توجد خطة سنوية لسنة " + year + ".");
            var items = plan.Items.AsEnumerable();
            if (muni is not null)
            {
                var ids = (await Filtered(muni.Id)).Select(e => e.Id).ToHashSet();
                items = items.Where(i => ids.Contains(i.ElementId));
            }
            var list = items.ToList();
            decimal approved = list.Where(i => i.Status is ItemStatus.Approved or ItemStatus.InExecution or ItemStatus.Executed).Sum(i => i.Cost);
            decimal executed = list.Where(i => i.Status == ItemStatus.Executed).Sum(i => i.Cost);
            decimal proposed = list.Where(i => i.Status == ItemStatus.Proposed).Sum(i => i.Cost);
            return Text($"خطة {plan.Year}: الميزانية {Fmt.Money(plan.TotalBudget)}، المعتمد {Fmt.Money(approved)}، المقترح {Fmt.Money(proposed)}، المنفّذ {Fmt.Money(executed)}، والمتبقي من الميزانية {Fmt.Money(plan.TotalBudget - approved)}.");
        }

        if (Has("مقاول", "عقد", "العقود"))
        {
            var contracts = await _db.Contracts.AsNoTracking().ToListAsync();
            var orders = await _db.WorkOrders.AsNoTracking().Include(o => o.Costs).ToListAsync();
            var vm = Text("أداء المقاولين محسوب من أوامر الصيانة المرتبطة بعقودهم.");
            vm.Headers = new() { "المقاول", "العقد", "الأوامر", "المتأخر", "التكلفة" };
            vm.Rows = contracts.Select(c =>
            {
                var mine = orders.Where(o => o.ContractId == c.Id).ToList();
                int late = mine.Count(o => (o.Status == OrderStatus.Draft || o.Status == OrderStatus.InProgress) && o.DueAt != null && o.DueAt.Value.Date < Clock.Today);
                return new List<string> { c.Contractor, c.Number, mine.Count.ToString(), late.ToString(), Fmt.Money(mine.SelectMany(o => o.Costs).Sum(x => x.Total)) };
            }).ToList();
            return vm;
        }

        if (Has("توقع", "توقعات", "عشر سنوات", "الميزانية اللازمة"))
        {
            var forecast = await _forecast.Build("none");
            return Text($"متوسط الحالة الآن {Fmt.N1(forecast.AvgNow)}. بعد 10 سنوات بلا تدخل {Fmt.N1(forecast.NoneAvg10)}، ومع الخطة المعتمدة {Fmt.N1(forecast.PlanAvg10)}، ومع الحفاظ على مستوى الخدمة {Fmt.N1(forecast.HoldAvg10)}. الإنفاق اللازم خلال عشر سنوات للإبقاء على المؤشر عند 70 فأعلى هو {Fmt.Money(forecast.BudgetToHold)} (حوالي {Fmt.Money(forecast.AnnualHold)} سنوياً).");
        }

        if (Has("مركب", "pcr", "سلامة", "احتكاك"))
        {
            var snaps = await _db.PcrSnapshots.AsNoTracking().Include(p => p.Element).OrderByDescending(p => p.ComputedAt).Take(8).ToListAsync();
            if (snaps.Count == 0) return Text("لا توجد قياسات معتمدة بعد. المؤشر المركّب يُحسب فقط من دفعات المسح التي اجتازت بوابة الجودة واعتُمدت.");
            var vm = Text("أحدث نتائج PCR من القياسات المعتمدة. مؤشر السلامة مستقل ويُشتق من الاحتكاك.");
            vm.Headers = new() { "العنصر", "PCR", "الركوب", "التشقق", "التخدد", "الإنشائي", "السلامة" };
            vm.Rows = snaps.Select(p => new List<string>
            {
                p.Element?.Code ?? "",
                Fmt.N1(p.Pcr), Fmt.N1(p.Ride), Fmt.N1(p.Crack), Fmt.N1(p.Rut), Fmt.N1(p.Structural), Fmt.N1(p.Safety)
            }).ToList();
            return vm;
        }

        if (Has("حداثة", "آخر مسح", "عمر المسح"))
        {
            int months = await _config.Int("survey.staleMonths", 24);
            var elements = await Filtered(muni?.Id);
            int fresh = elements.Count(e => e.LastSurveyAt != null && e.LastSurveyAt.Value.Date >= Clock.Today.AddMonths(-months));
            int stale = elements.Count - fresh;
            decimal pct = elements.Count == 0 ? 0 : Math.Round(fresh * 100m / elements.Count, 1);
            return Text($"خلال آخر {months} شهراً: {fresh} عنصراً بمسح حديث ({Fmt.Pct(pct)})، و{stale} عنصراً يحتاج إدراجه في برنامج المسح القادم.");
        }

        if (Has("أصل", "أصول", "فحص الأصل"))
        {
            var assets = await _db.Assets.AsNoTracking().Include(a => a.Element).ThenInclude(e => e!.Municipality).ToListAsync();
            if (muni is not null) assets = assets.Where(a => a.Element?.MunicipalityId == muni.Id).ToList();
            int late = assets.Count(a => a.LastInspectionAt == null || a.LastInspectionAt.Value.Date.AddDays(a.IntervalDays) < Clock.Today);
            return Text($"الأصول المسجّلة {assets.Count}، والمتأخر فحصها {late}. تغيير حالة الأصل يُسجَّل فحصاً ويظهر المتأخر في التنبيهات.");
        }

        if (Has("أمر", "أوامر", "تكلفة"))
        {
            var orders = await _db.WorkOrders.AsNoTracking().Include(o => o.Costs).ToListAsync();
            int open = orders.Count(o => o.Status is OrderStatus.Draft or OrderStatus.InProgress);
            decimal cost = orders.Where(o => o.Status == OrderStatus.Completed).SelectMany(o => o.Costs).Sum(c => c.Total);
            return Text($"أوامر الصيانة {orders.Count}، منها {open} غير مكتملة. تكلفة الأوامر المكتملة {Fmt.Money(cost)}.");
        }

        return Text("لم أطابق السؤال بأداة حساب محددة، ولن أقدّر رقماً. جرّب سؤالاً عن مساحة الشبكة، أو العناصر الضعيفة، أو بلاغ متأخر، أو حالة عنصر برمزه، أو ميزانية الخطة.");
    }

    private async Task<List<NetworkElement>> Filtered(int? municipalityId) =>
        await ElementFilters.Load(_db, new ElementQuery { M = municipalityId });

    private async Task<List<(string Name, int Poor, int Assessed, decimal Ratio, decimal Avg)>> MunicipalityRatios()
    {
        var elements = await _db.Elements.AsNoTracking().Include(e => e.Municipality).ToListAsync();
        return elements.GroupBy(e => e.Municipality?.Name ?? "—")
            .Select(g =>
            {
                int assessed = g.Count(e => e.Band != CondBand.Unknown);
                int poor = g.Count(e => e.Band == CondBand.Poor);
                var weighted = g.Where(e => e.Udi.HasValue && e.AreaM2 > 0).ToList();
                decimal avg = weighted.Count == 0 ? 0 : weighted.Sum(e => e.Udi!.Value * e.AreaM2) / weighted.Sum(e => e.AreaM2);
                decimal ratio = assessed == 0 ? 0 : Math.Round(poor * 100m / assessed, 1);
                return (g.Key, poor, assessed, ratio, Math.Round(avg, 1));
            })
            .Where(r => r.assessed > 0)
            .OrderByDescending(r => r.ratio)
            .ThenBy(r => r.Item5)
            .ToList();
    }

    private static AssistantVm Text(string text) => new() { Text = text };
}
