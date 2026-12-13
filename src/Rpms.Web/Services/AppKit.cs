using System.Globalization;
using System.Linq.Expressions;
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
    public const int ElementPageSize = 12;

    public static (List<T> Items, PagerVm Pager) Slice<T>(IEnumerable<T> source, int page, int size = ElementPageSize)
    {
        var list = source.ToList();
        return (PageItems(list, page, size), For(list.Count, page, size));
    }

    public static PagerVm For(int total, int page, int size)
    {
        if (size < 1) size = ElementPageSize;
        int pages = Math.Max(1, (int)Math.Ceiling(total / (double)size));
        page = Math.Clamp(page < 1 ? 1 : page, 1, pages);
        return new PagerVm { Page = page, Pages = pages, Total = total };
    }

    public static List<T> PageItems<T>(IReadOnlyList<T> list, int page, int size)
    {
        var pager = For(list.Count, page, size);
        return list.Skip((pager.Page - 1) * size).Take(size).ToList();
    }
}

public static class ElementFilters
{
    public static async Task<List<NetworkElement>> Load(AppDbContext db, ElementQuery query, bool includeLookups = true)
    {
        // Names are a join of three small tables. Skipping them would still read every matching element.
        _ = includeLookups;
        var rows = await SelectRows(Query(db, query)).ToListAsync();
        return rows.Select(ToElement).ToList();
    }

    public static async Task<(List<NetworkElement> Items, PagerVm Pager)> Page(AppDbContext db, ElementQuery query, int size = Pages.ElementPageSize)
    {
        if (size < 1) size = Pages.ElementPageSize;
        var filtered = Query(db, query);
        int total = await filtered.CountAsync();
        var pager = Pages.For(total, query.P, size);
        var rows = await SelectRows(filtered).Skip((pager.Page - 1) * size).Take(size).ToListAsync();
        return (rows.Select(ToElement).ToList(), pager);
    }

    public static IQueryable<NetworkElement> Query(AppDbContext db, ElementQuery query)
    {
        IQueryable<NetworkElement> set = db.Elements.AsNoTracking();
        if (query.M is int muni) set = set.Where(e => e.MunicipalityId == muni);
        if (query.S is int sector) set = set.Where(e => e.SectorId == sector);
        if (query.K is ElementKind kind) set = set.Where(e => e.Kind == kind);
        if (query.O is OpStatus status) set = set.Where(e => e.Status == status);
        if (query.B is CondBand band) set = set.Where(e => e.Band == band);
        if (query.C is RoadClass road) set = set.Where(e => e.Class == road);
        set = ApplyAge(set, query.Age);
        // TreatMatrix.Suggest is Monitor when UDI is missing or at least 85.
        if (query.Rec) set = set.Where(e => e.Udi != null && e.Udi < 85m);
        if (!string.IsNullOrWhiteSpace(query.Q)) set = ApplySearch(set, query.Q);
        return set.OrderBy(e => e.Code);
    }

    /// <summary>List and export columns only. GeoJson is not selected.</summary>
    public static IQueryable<ElementListRow> SelectRows(IQueryable<NetworkElement> query) =>
        query.Select(e => new ElementListRow
        {
            Id = e.Id,
            Code = e.Code,
            Name = e.Name,
            Kind = e.Kind,
            Class = e.Class,
            Status = e.Status,
            LengthKm = e.LengthKm,
            WidthM = e.WidthM,
            AreaM2 = e.AreaM2,
            LaneCount = e.LaneCount,
            Udi = e.Udi,
            Pci = e.Pci,
            Pcr = e.Pcr,
            Band = e.Band,
            LastTreatment = e.LastTreatment,
            LastTreatmentAt = e.LastTreatmentAt,
            LastContractRef = e.LastContractRef,
            LastSurveyAt = e.LastSurveyAt,
            FromPoint = e.FromPoint,
            ToPoint = e.ToPoint,
            MunicipalityId = e.MunicipalityId,
            DistrictId = e.DistrictId,
            SectorId = e.SectorId,
            MunicipalityName = e.Municipality != null ? e.Municipality.Name : null,
            DistrictName = e.District != null ? e.District.Name : null,
            SectorName = e.Sector != null ? e.Sector.Name : null
        });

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

    static IQueryable<NetworkElement> ApplyAge(IQueryable<NetworkElement> set, string? age)
    {
        if (string.IsNullOrWhiteSpace(age) || age == "any") return set;
        var today = Clock.Today;
        var y1 = today.AddDays(-365);
        var y3 = today.AddDays(-365 * 3);
        var y5 = today.AddDays(-365 * 5);
        return age switch
        {
            "none" => set.Where(e => e.LastTreatmentAt == null),
            "y1" => set.Where(e => e.LastTreatmentAt != null && e.LastTreatmentAt.Value.Date >= y1),
            "y3" => set.Where(e => e.LastTreatmentAt != null && e.LastTreatmentAt.Value.Date < y1 && e.LastTreatmentAt.Value.Date >= y3),
            "y5" => set.Where(e => e.LastTreatmentAt != null && e.LastTreatmentAt.Value.Date < y3 && e.LastTreatmentAt.Value.Date >= y5),
            "old" => set.Where(e => e.LastTreatmentAt != null && e.LastTreatmentAt.Value.Date < y5),
            _ => set
        };
    }

    static IQueryable<NetworkElement> ApplySearch(IQueryable<NetworkElement> set, string raw)
    {
        var needle = ArabicText.Norm(raw);
        if (needle.Length == 0) return set;
        var parameter = Expression.Parameter(typeof(NetworkElement), "e");
        Expression Hit(Expression text) =>
            Expression.Call(Fold(text), nameof(string.Contains), Type.EmptyTypes, Expression.Constant(needle));
        Expression Prop(Expression target, string name) => Expression.Property(target, name);

        var district = Prop(parameter, nameof(NetworkElement.District));
        var municipality = Prop(parameter, nameof(NetworkElement.Municipality));
        Expression body = Expression.OrElse(
            Hit(Prop(parameter, nameof(NetworkElement.Code))),
            Expression.OrElse(
                Hit(Prop(parameter, nameof(NetworkElement.Name))),
                Expression.OrElse(
                    Hit(Prop(parameter, nameof(NetworkElement.FromPoint))),
                    Expression.OrElse(
                        Hit(Prop(parameter, nameof(NetworkElement.ToPoint))),
                        Expression.OrElse(
                            Expression.AndAlso(
                                Expression.NotEqual(district, Expression.Constant(null, typeof(District))),
                                Hit(Prop(district, nameof(District.Name)))),
                            Expression.AndAlso(
                                Expression.NotEqual(municipality, Expression.Constant(null, typeof(Municipality))),
                                Hit(Prop(municipality, nameof(Municipality.Name)))))))));
        var predicate = Expression.Lambda<Func<NetworkElement, bool>>(body, parameter);
        return set.Where(predicate);
    }

    static Expression Fold(Expression value)
    {
        var replace = typeof(string).GetMethod(nameof(string.Replace), new[] { typeof(string), typeof(string) })!;
        var trim = typeof(string).GetMethod(nameof(string.Trim), Type.EmptyTypes)!;
        var lower = typeof(string).GetMethod(nameof(string.ToLower), Type.EmptyTypes)!;
        Expression body = Expression.Call(value, trim);
        (string From, string To)[] pairs =
        [
            ("أ", "ا"), ("إ", "ا"), ("آ", "ا"),
            ("ة", "ه"), ("ى", "ي"), ("ؤ", "و"), ("ئ", "ي"),
            ("ـ", "")
        ];
        foreach (var pair in pairs)
            body = Expression.Call(body, replace, Expression.Constant(pair.From), Expression.Constant(pair.To));
        return Expression.Call(body, lower);
    }

    public static NetworkElement ToElement(ElementListRow row) => new()
    {
        Id = row.Id,
        Code = row.Code,
        Name = row.Name,
        Kind = row.Kind,
        Class = row.Class,
        Status = row.Status,
        LengthKm = row.LengthKm,
        WidthM = row.WidthM,
        AreaM2 = row.AreaM2,
        LaneCount = row.LaneCount,
        Udi = row.Udi,
        Pci = row.Pci,
        Pcr = row.Pcr,
        Band = row.Band,
        LastTreatment = row.LastTreatment,
        LastTreatmentAt = row.LastTreatmentAt,
        LastContractRef = row.LastContractRef,
        LastSurveyAt = row.LastSurveyAt,
        FromPoint = row.FromPoint,
        ToPoint = row.ToPoint,
        MunicipalityId = row.MunicipalityId,
        DistrictId = row.DistrictId,
        SectorId = row.SectorId,
        Municipality = row.MunicipalityName is null ? null : new Municipality { Id = row.MunicipalityId, Name = row.MunicipalityName },
        District = row.DistrictName is null ? null : new District { Id = row.DistrictId ?? 0, Name = row.DistrictName, MunicipalityId = row.MunicipalityId },
        Sector = row.SectorName is null ? null : new Sector { Id = row.SectorId, Name = row.SectorName }
    };

    public sealed class ElementListRow
    {
        public int Id { get; set; }
        public string Code { get; set; } = "";
        public string Name { get; set; } = "";
        public ElementKind Kind { get; set; }
        public RoadClass Class { get; set; }
        public OpStatus Status { get; set; }
        public decimal LengthKm { get; set; }
        public decimal WidthM { get; set; }
        public decimal AreaM2 { get; set; }
        public int LaneCount { get; set; }
        public decimal? Udi { get; set; }
        public decimal? Pci { get; set; }
        public decimal? Pcr { get; set; }
        public CondBand Band { get; set; }
        public TreatKind? LastTreatment { get; set; }
        public DateTime? LastTreatmentAt { get; set; }
        public string LastContractRef { get; set; } = "";
        public DateTime? LastSurveyAt { get; set; }
        public string FromPoint { get; set; } = "";
        public string ToPoint { get; set; } = "";
        public int MunicipalityId { get; set; }
        public int? DistrictId { get; set; }
        public int SectorId { get; set; }
        public string? MunicipalityName { get; set; }
        public string? DistrictName { get; set; }
        public string? SectorName { get; set; }
    }
}
