using System.Globalization;
using System.Text;

namespace Rpms.Web.Services;

public static class Clock
{
    private static readonly TimeZoneInfo Zone = Resolve();

    private static TimeZoneInfo Resolve()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Asia/Riyadh"); }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.CreateCustomTimeZone("AST", TimeSpan.FromHours(3), "Arabia", "Arabia");
        }
    }

    public static DateTime Now => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Zone);
    public static DateTime Today => Now.Date;
}

public static class Fmt
{
    public static readonly CultureInfo Ar = Build();

    private static CultureInfo Build()
    {
        var culture = new CultureInfo("ar-EG");
        culture.NumberFormat.NumberDecimalSeparator = ".";
        culture.NumberFormat.NumberGroupSeparator = ",";
        return culture;
    }

    public static string N0(decimal value) => value.ToString("N0", Ar);
    public static string N1(decimal value) => value.ToString("N1", Ar);
    public static string Money(decimal value) => N0(value) + " ريال";
    public static string Date(DateTime value) => value.ToString("d MMMM yyyy", Ar);
    public static string DateShort(DateTime value) => value.ToString("yyyy-MM-dd", Ar);
    public static string Pct(decimal value) => value.ToString("N1", Ar) + "%";
}

public static class Labels
{
    public static string Role(AppRole role) => role switch
    {
        AppRole.Admin => "مدير النظام",
        AppRole.Manager => "مدير إدارة",
        AppRole.Engineer => "مهندس",
        AppRole.Inspector => "فاحص",
        _ => "مشاهد"
    };

    public static string Kind(ElementKind kind) => kind switch
    {
        ElementKind.Section => "مقطع",
        ElementKind.Intersection => "تقاطع",
        ElementKind.Region => "منطقة",
        _ => "شارع فرعي"
    };

    public static string KindPlural(ElementKind kind) => kind switch
    {
        ElementKind.Section => "مقاطع",
        ElementKind.Intersection => "تقاطعات",
        ElementKind.Region => "مناطق",
        _ => "شوارع فرعية"
    };

    public static string Surface(SurfaceKind surface) => surface switch
    {
        SurfaceKind.Asphalt => "أسفلت",
        SurfaceKind.Concrete => "خرسانة",
        SurfaceKind.Block => "بلاط",
        _ => "ترابي"
    };

    public static string Op(OpStatus status) => status == OpStatus.Active ? "نشط" : "غير نشط";

    public static string Band(CondBand band) => band switch
    {
        CondBand.Excellent => "ممتاز",
        CondBand.Good => "جيد",
        CondBand.Acceptable => "مقبول",
        CondBand.Poor => "ضعيف",
        _ => "غير مقيّم"
    };

    public static string BandCss(CondBand band) => band switch
    {
        CondBand.Excellent => "excellent",
        CondBand.Good => "good",
        CondBand.Acceptable => "acceptable",
        CondBand.Poor => "poor",
        _ => "unknown"
    };

    public static string Source(CondSource source) => source switch
    {
        CondSource.Gis => "جرد GIS",
        CondSource.Pci => "فحص PCI",
        CondSource.Pcr => "مسح PCR",
        CondSource.Blend => "PCI + PCR",
        CondSource.Treatment => "بعد المعالجة",
        _ => "—"
    };

    public static string AssetKindName(AssetKind kind) => kind switch
    {
        AssetKind.Sign => "لوحة",
        AssetKind.Marking => "دهان أرضي",
        AssetKind.Lighting => "إنارة",
        AssetKind.Drainage => "تصريف",
        AssetKind.Barrier => "حاجز",
        AssetKind.Sidewalk => "رصيف",
        _ => "غطاء غرفة"
    };

    public static string AssetStateName(AssetState state) => state switch
    {
        AssetState.Good => "جيد",
        AssetState.Acceptable => "مقبول",
        AssetState.Poor => "ضعيف",
        _ => "تالف"
    };

    public static string Priority(TicketPriority priority) => priority switch
    {
        TicketPriority.Critical => "حرجة",
        TicketPriority.High => "عالية",
        TicketPriority.Medium => "متوسطة",
        _ => "منخفضة"
    };

    public static string TicketStatusName(TicketStatus status) => status switch
    {
        TicketStatus.New => "جديد",
        TicketStatus.InProgress => "قيد المعالجة",
        TicketStatus.Converted => "محوّل لأمر",
        _ => "مغلق"
    };

    public static string TicketKindName(TicketKind kind) => kind switch
    {
        TicketKind.Pothole => "حفرة",
        TicketKind.Drainage => "تصريف",
        TicketKind.Lighting => "إنارة",
        TicketKind.Marking => "دهان",
        TicketKind.Crack => "تشقق",
        _ => "أخرى"
    };

    public static string OrderStatusName(OrderStatus status) => status switch
    {
        OrderStatus.Draft => "مسودة",
        OrderStatus.InProgress => "قيد التنفيذ",
        OrderStatus.Completed => "مكتمل",
        _ => "ملغى"
    };

    public static string OrderSourceName(OrderSource source) => source switch
    {
        OrderSource.Complaint => "بلاغ",
        OrderSource.Preventive => "جدول وقائي",
        OrderSource.Asset => "أصل",
        OrderSource.Plan => "بند خطة",
        _ => "مباشر"
    };

    public static string Treat(TreatKind? treatment) => treatment switch
    {
        TreatKind.CrackSeal => "إغلاق تشققات",
        TreatKind.ThinOverlay => "طبقة سطحية رقيقة",
        TreatKind.MillOverlay => "كشط وإعادة سفلتة",
        TreatKind.Reconstruction => "إعادة إنشاء",
        TreatKind.Patching => "ترقيع",
        TreatKind.Preventive => "صيانة وقائية",
        TreatKind.Monitor => "مراقبة",
        _ => "—"
    };

    public static string Item(ItemStatus status) => status switch
    {
        ItemStatus.Proposed => "مقترح",
        ItemStatus.Approved => "معتمد",
        ItemStatus.InExecution => "قيد التنفيذ",
        ItemStatus.Executed => "منفّذ",
        _ => "مرفوض"
    };

    public static string Batch(BatchStatus status) => status switch
    {
        BatchStatus.Imported => "مستوردة",
        BatchStatus.InReview => "بانتظار المراجعة",
        BatchStatus.Verified => "متحقق منها",
        BatchStatus.Accepted => "مقبولة",
        _ => "مرفوضة"
    };

    public static string Cost(CostKind kind) => kind switch
    {
        CostKind.Labor => "عمالة",
        CostKind.Equipment => "معدات",
        _ => "مواد"
    };

    public static string Dir(LaneDir dir) => dir switch
    {
        LaneDir.Northbound => "شمال",
        LaneDir.Southbound => "جنوب",
        LaneDir.Eastbound => "شرق",
        _ => "غرب"
    };

    public static string Use(LaneUse use) => use switch
    {
        LaneUse.Through => "مرور مباشر",
        LaneUse.Turn => "انعطاف",
        _ => "كتف"
    };

    public static string Ago(DateTime? date)
    {
        if (date is null) return "بدون سجل";
        var days = Math.Max(0, (Clock.Today - date.Value.Date).Days);
        if (days < 1) return "اليوم";
        if (days == 1) return "منذ يوم";
        if (days < 30) return $"منذ {days} يوماً";
        var months = days / 30;
        if (months < 12) return months == 1 ? "منذ شهر" : months == 2 ? "منذ شهرين" : $"منذ {months} أشهر";
        var years = days / 365;
        return years switch
        {
            1 => "منذ سنة",
            2 => "منذ سنتين",
            _ => $"منذ {years} سنوات"
        };
    }

    public static string Maintenance(NetworkElement element)
    {
        if (element.LastTreatmentAt is null || element.LastTreatment is null)
            return "بدون سجل صيانة";
        return $"{Treat(element.LastTreatment)} · {DateShort(element.LastTreatmentAt.Value)} · {Ago(element.LastTreatmentAt)}";
    }

    private static string DateShort(DateTime value) => Fmt.DateShort(value);
}

public static class Authx
{
    public static bool In(this ClaimsPrincipal user, params AppRole[] roles) =>
        roles.Any(role => user.IsInRole(role.ToString()));

    public static bool CanInspect(this ClaimsPrincipal user) =>
        user.In(AppRole.Admin, AppRole.Manager, AppRole.Engineer, AppRole.Inspector);

    public static bool CanEngineer(this ClaimsPrincipal user) =>
        user.In(AppRole.Admin, AppRole.Manager, AppRole.Engineer);

    public static bool CanManage(this ClaimsPrincipal user) =>
        user.In(AppRole.Admin, AppRole.Manager);

    public static bool IsAdmin(this ClaimsPrincipal user) => user.In(AppRole.Admin);

    public static int Id(this ClaimsPrincipal user) =>
        int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "0");
}

public static class CsvFile
{
    public static byte[] Make(IEnumerable<string> headers, IEnumerable<IEnumerable<string?>> rows)
    {
        var builder = new StringBuilder();
        builder.Append('\uFEFF');
        builder.AppendLine(string.Join(",", headers.Select(Escape)));
        foreach (var row in rows)
            builder.AppendLine(string.Join(",", row.Select(cell => Escape(cell ?? ""))));
        return Encoding.UTF8.GetBytes(builder.ToString());
    }

    public static List<string[]> Parse(string text)
    {
        var rows = new List<string[]>();
        using var reader = new StringReader(text.TrimStart('\uFEFF'));
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            rows.Add(Split(line));
        }
        return rows;
    }

    private static string[] Split(string line)
    {
        var cells = new List<string>();
        var current = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char ch = line[i];
            if (quoted)
            {
                if (ch == '"' && i + 1 < line.Length && line[i + 1] == '"') { current.Append('"'); i++; }
                else if (ch == '"') quoted = false;
                else current.Append(ch);
            }
            else if (ch == '"') quoted = true;
            else if (ch == ',') { cells.Add(current.ToString().Trim()); current.Clear(); }
            else current.Append(ch);
        }
        cells.Add(current.ToString().Trim());
        return cells.ToArray();
    }

    private static string Escape(string value)
    {
        if (value.Contains('"') || value.Contains(',') || value.Contains('\n'))
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        return value;
    }
}

public static class Pages
{
    public static (List<T> Items, PagerVm Pager) Slice<T>(IEnumerable<T> source, int page, int size = 12)
    {
        var list = source.ToList();
        int pages = Math.Max(1, (int)Math.Ceiling(list.Count / (double)size));
        page = Math.Clamp(page < 1 ? 1 : page, 1, pages);
        return (list.Skip((page - 1) * size).Take(size).ToList(), new PagerVm { Page = page, Pages = pages, Total = list.Count });
    }
}

public static class ElementFilters
{
    public static async Task<List<NetworkElement>> Load(AppDbContext db, ElementQuery query, bool includeLookups = true)
    {
        IQueryable<NetworkElement> set = db.Elements.AsNoTracking();
        if (includeLookups)
            set = set.Include(e => e.Municipality).Include(e => e.District).Include(e => e.Sector);
        if (query.M is int muni) set = set.Where(e => e.MunicipalityId == muni);
        if (query.S is int sector) set = set.Where(e => e.SectorId == sector);
        if (query.K is ElementKind kind) set = set.Where(e => e.Kind == kind);
        if (query.O is OpStatus status) set = set.Where(e => e.Status == status);
        if (query.B is CondBand band) set = set.Where(e => e.Band == band);
        if (query.C is RoadClass road) set = set.Where(e => e.Class == road);

        var list = await set.OrderBy(e => e.Code).ToListAsync();
        if (!string.IsNullOrWhiteSpace(query.Q))
        {
            list = list.Where(e =>
                ArabicText.Contains(e.Code, query.Q) ||
                ArabicText.Contains(e.Name, query.Q) ||
                ArabicText.Contains(e.District?.Name, query.Q) ||
                ArabicText.Contains(e.Municipality?.Name, query.Q) ||
                ArabicText.Contains(e.FromPoint, query.Q) ||
                ArabicText.Contains(e.ToPoint, query.Q)).ToList();
        }
        if (!string.IsNullOrWhiteSpace(query.Age) && query.Age != "any")
            list = list.Where(e => AgeMatches(e, query.Age)).ToList();
        if (query.Rec)
            list = list.Where(e => TreatMatrix.Suggest(e.Udi) != TreatKind.Monitor).ToList();
        return list;
    }

    public static bool AgeMatches(NetworkElement element, string age)
    {
        if (age == "none") return element.LastTreatmentAt is null;
        if (element.LastTreatmentAt is null) return false;
        var days = (Clock.Today - element.LastTreatmentAt.Value.Date).Days;
        return age switch
        {
            "y1" => days <= 365,
            "y3" => days > 365 && days <= 365 * 3,
            "y5" => days > 365 * 3 && days <= 365 * 5,
            "old" => days > 365 * 5,
            _ => true
        };
    }
}
