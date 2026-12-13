namespace Rpms.Domain;

public record DistressDef(int Code, string NameAr, string NameEn, string Unit, bool IsCount);

public static class DistressCatalog
{
    public static readonly IReadOnlyList<DistressDef> All = new DistressDef[]
    {
        new(1, "التشقق التمساحي", "Alligator Cracking", "م²", false),
        new(2, "النضح", "Bleeding", "م²", false),
        new(3, "التشقق الكتلي", "Block Cracking", "م²", false),
        new(4, "النتوءات والهبوط", "Bumps and Sags", "م", false),
        new(5, "التموج", "Corrugation", "م²", false),
        new(6, "الانخفاض", "Depression", "م²", false),
        new(7, "تشقق الحافة", "Edge Cracking", "م", false),
        new(8, "التشقق الانعكاسي", "Joint Reflection Cracking", "م", false),
        new(9, "فرق منسوب المسار/الكتف", "Lane/Shoulder Drop-off", "م", false),
        new(10, "التشقق الطولي والعرضي", "Longitudinal and Transverse Cracking", "م", false),
        new(11, "الترقيع وقطوع المرافق", "Patching and Utility Cut Patching", "م²", false),
        new(12, "صقل الحصى", "Polished Aggregate", "م²", false),
        new(13, "الحفر", "Potholes", "عدد", true),
        new(14, "تقاطع سكة حديد", "Railroad Crossing", "م²", false),
        new(15, "التخدد", "Rutting", "م²", false),
        new(16, "الإزاحة", "Shoving", "م²", false),
        new(17, "التشقق الانزلاقي", "Slippage Cracking", "م²", false),
        new(18, "الانتفاخ", "Swell", "م²", false),
        new(19, "التجوية والتطاير", "Weathering and Raveling", "م²", false)
    };

    public static DistressDef? Find(int code) => All.FirstOrDefault(d => d.Code == code);
}

public record DeductLine(int Code, string Severity, double Quantity, string Unit, double Density, double Deduct);

public record PciResult(double Pci, CondBand Band, double TotalDeduct, double MaxCdv, int Q, int Allowed, IReadOnlyList<DeductLine> Lines);

/// <summary>
/// مؤشر حالة الرصف وفق خطوات ASTM D6433 (الخصم، العدد المسموح m، قيمة الخصم المصحّحة CDV، ثم PCI = 100 − CDV).
/// منحنيات الخصم هنا تقريب هندسي تشغيلي وليست مخططات ASTM المرخّصة.
/// </summary>
public static class PciMath
{
    public static PciResult Compute(double sampleArea, IEnumerable<(int Code, string Severity, double Quantity)> items)
    {
        if (sampleArea <= 0) sampleArea = 225;
        var lines = new List<DeductLine>();
        foreach (var item in items)
        {
            if (item.Quantity <= 0) continue;
            var def = DistressCatalog.Find(item.Code);
            if (def is null) continue;
            var sev = NormalizeSeverity(item.Severity);
            double density = def.IsCount ? item.Quantity : item.Quantity / sampleArea * 100.0;
            double dv = Deduct(item.Code, sev, density);
            if (dv <= 0) continue;
            lines.Add(new DeductLine(item.Code, sev, item.Quantity, def.Unit, Math.Round(density, 2), Math.Round(dv, 2)));
        }

        if (lines.Count == 0)
            return new PciResult(100, CondBand.Excellent, 0, 0, 0, 1, lines);

        var values = lines.Select(l => l.Deduct).OrderByDescending(v => v).ToList();
        double hdv = values[0];
        double m = 1 + (9.0 / 98.0) * (100.0 - hdv);
        var limited = Limit(values, m);
        double maxCdv = 0;
        int qUsed = 1;
        var working = new List<double>(limited);
        for (int guard = 0; guard < 12; guard++)
        {
            int q = working.Count(v => v > 2.0);
            if (q < 1) q = 1;
            double td = working.Sum();
            double cdv = CorrectedDeduct(td, q);
            if (cdv > maxCdv) { maxCdv = cdv; qUsed = q; }
            int idx = -1;
            double smallest = double.MaxValue;
            for (int i = 0; i < working.Count; i++)
            {
                if (working[i] > 2.0 && working[i] < smallest) { smallest = working[i]; idx = i; }
            }
            if (idx < 0 || q <= 1) break;
            working[idx] = 2.0;
        }

        double pci = Math.Clamp(Math.Round(100 - maxCdv, 1), 0, 100);
        return new PciResult(pci, Bands.Of((decimal)pci), Math.Round(limited.Sum(), 2), Math.Round(maxCdv, 2), qUsed, (int)Math.Floor(m), lines);
    }

    public static string NormalizeSeverity(string? severity)
    {
        var s = (severity ?? "L").Trim().ToUpperInvariant();
        return s is "H" or "M" or "L" ? s : "L";
    }

    public static double Deduct(int code, string severity, double density)
    {
        if (density <= 0) return 0;
        int family = code switch
        {
            1 or 3 => 1,
            7 or 8 or 10 => 2,
            4 or 5 or 6 or 9 or 15 or 16 or 18 or 14 or 17 => 3,
            2 or 12 or 19 => 4,
            11 => 5,
            13 => 6,
            _ => 4
        };
        double k = family switch { 1 => 8, 2 => 5, 3 => 6, 4 => 3.5, 5 => 4, 6 => 12, _ => 4 };
        double p = family == 6 ? 0.70 : 0.62;
        double cap = 55;
        var sev = NormalizeSeverity(severity);
        if (sev == "M") { k *= 1.45; cap = 85; }
        if (sev == "H") { k *= 2.10; cap = 100; }
        double dv = k * Math.Pow(density, p);
        return Math.Clamp(dv, 0, cap);
    }

    public static List<double> Limit(List<double> sortedDesc, double m)
    {
        int full = Math.Max(1, (int)Math.Floor(m));
        double frac = m - Math.Floor(m);
        if (sortedDesc.Count <= full) return new List<double>(sortedDesc);
        var kept = sortedDesc.Take(full).ToList();
        if (frac > 0.001 && full < sortedDesc.Count)
            kept.Add(sortedDesc[full] * frac);
        return kept;
    }

    /// <summary>تقريب منحنى CDV: عند q=1 تكون CDV = مجموع الخصم، ومع زيادة q ينخفض الخصم المصحّح.</summary>
    public static decimal Weighted(IEnumerable<(decimal Pci, decimal Area)> samples)
    {
        var list = samples.ToList();
        var area = list.Sum(s => s.Area);
        if (list.Count == 0 || area <= 0) return 0;
        return Math.Round(list.Sum(s => s.Pci * s.Area) / area, 1);
    }

    public static double CorrectedDeduct(double totalDeduct, int q)
    {
        totalDeduct = Math.Clamp(totalDeduct, 0, 220);
        if (q <= 1) return Math.Min(100, totalDeduct);
        double intercept = q switch { 2 => -6, 3 => -10, 4 => -14, 5 => -16, _ => -18 };
        double slope = q switch { 2 => 0.90, 3 => 0.82, 4 => 0.75, 5 => 0.69, _ => 0.62 };
        return Math.Clamp(intercept + slope * totalDeduct, 0, 100);
    }
}

public record PcrResult(double Ride, double Crack, double Rut, double Structural, double Pcr, double Safety, string Interpretation);

public static class PcrMath
{
    public static double RideScore(double iri) => Clamp(100.0 * (5.5 - iri) / 4.5);
    public static double CrackScore(double crackingPct) => Clamp(100.0 - crackingPct * 2.2);
    public static double RutScore(double rutMm) => Clamp(100.0 - rutMm * 5.5);
    public static double StructuralScore(double deflectionMm) => Clamp(100.0 * (1.8 - deflectionMm) / 1.5);
    public static double SafetyScore(double friction) => Clamp((friction - 15.0) / 55.0 * 100.0);

    public static PcrResult Compute(double iri, double crackingPct, double rutMm, double deflectionMm, double friction)
    {
        double ride = RideScore(iri);
        double crack = CrackScore(crackingPct);
        double rut = RutScore(rutMm);
        double structural = StructuralScore(deflectionMm);
        double pcr = Math.Round(0.25 * ride + 0.30 * crack + 0.25 * rut + 0.20 * structural, 1);
        double safety = Math.Round(SafetyScore(friction), 1);
        return new PcrResult(Math.Round(ride, 1), Math.Round(crack, 1), Math.Round(rut, 1), Math.Round(structural, 1), pcr, safety, Interpret(ride, crack, rut, structural, safety));
    }

    public static string Interpret(double ride, double crack, double rut, double structural, double safety)
    {
        var parts = new List<(string Name, double Score)>
        {
            ("جودة الركوب", ride),
            ("التشقق", crack),
            ("التخدد", rut),
            ("القدرة الإنشائية", structural)
        };
        var worst = parts.MinBy(p => p.Score);
        string body = worst.Name switch
        {
            "القدرة الإنشائية" when worst.Score < 55 => "العامل الحاكم إنشائي. المعالجة السطحية لا تكفي، ويُفضَّل الكشط وإعادة السفلتة أو إعادة الإنشاء.",
            "التشقق" when worst.Score < 70 => "التشقق هو العامل الحاكم. المعالجة الأنسب إغلاق الشقوق أو طبقة سطحية رقيقة حسب الشدة.",
            "التخدد" when worst.Score < 70 => "التخدد هو العامل الحاكم. قد يلزم كشط وإعادة سفلتة لاستعادة المقطع العرضي.",
            "جودة الركوب" when worst.Score < 70 => "جودة الركوب هي العامل الحاكم. طبقة سطحية تحسّن الاستواء.",
            _ => "المكونات متقاربة والحالة ضمن المدى المقبول للمراقبة أو الصيانة الوقائية."
        };
        if (safety < 50)
            body += " مؤشر السلامة منخفض بسبب ضعف الاحتكاك، وهذه أولوية سلامة مستقلة عن المؤشر المركّب.";
        return body;
    }

    private static double Clamp(double v) => Math.Clamp(v, 0, 100);
}

public static class Bands
{
    public static CondBand Of(decimal? score)
    {
        if (score is null) return CondBand.Unknown;
        if (score >= 85) return CondBand.Excellent;
        if (score >= 70) return CondBand.Good;
        if (score >= 55) return CondBand.Acceptable;
        return CondBand.Poor;
    }
}

public static class TreatMatrix
{
    public static TreatKind Suggest(decimal? udi)
    {
        if (udi is null) return TreatKind.Monitor;
        if (udi >= 85) return TreatKind.Monitor;
        if (udi >= 70) return TreatKind.CrackSeal;
        if (udi >= 55) return TreatKind.ThinOverlay;
        if (udi >= 40) return TreatKind.MillOverlay;
        return TreatKind.Reconstruction;
    }

    public static decimal ClassWeight(RoadClass c) => c switch
    {
        RoadClass.A => 1.4m,
        RoadClass.B => 1.2m,
        RoadClass.C => 1.0m,
        _ => 0.8m
    };

    public static decimal Priority(decimal udi, RoadClass c, decimal area)
    {
        double log = Math.Log10((double)Math.Max(area, 10));
        return Math.Round((100m - udi) * ClassWeight(c) * (decimal)log, 1);
    }

    public static decimal AfterTreatment(decimal current, TreatKind treatment) => treatment switch
    {
        TreatKind.CrackSeal => Math.Min(92, current + 10),
        TreatKind.Preventive => Math.Min(92, current + 8),
        TreatKind.Patching => Math.Min(90, current + 6),
        TreatKind.ThinOverlay => Math.Max(current, 86),
        TreatKind.MillOverlay => Math.Max(current, 93),
        TreatKind.Reconstruction => 98,
        _ => current
    };
}

public static class ForecastMath
{
    public static decimal DefaultRate(RoadClass c) => c switch
    {
        RoadClass.A => 2.5m,
        RoadClass.B => 3.2m,
        RoadClass.C => 4.2m,
        _ => 5.2m
    };

    public static decimal Project(decimal start, decimal annualDrop, int years) =>
        Math.Max(0, Math.Round(start - annualDrop * years, 1));
}

public static class Duties
{
    public static bool CanApprove(int actorId, int authorId) => actorId > 0 && actorId != authorId;
}

public static class ArabicText
{
    public static string Norm(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        var s = value.Trim().ToLowerInvariant();
        s = s.Replace('أ', 'ا').Replace('إ', 'ا').Replace('آ', 'ا')
            .Replace('ة', 'ه').Replace('ى', 'ي').Replace('ؤ', 'و').Replace('ئ', 'ي')
            .Replace("ـ", "");
        return s;
    }

    public static bool Contains(string? haystack, string? needle)
    {
        var n = Norm(needle);
        if (n.Length == 0) return true;
        return Norm(haystack).Contains(n, StringComparison.Ordinal);
    }
}

public static class SurveyRules
{
    public record Finding(bool IsError, string Message);

    public static List<Finding> Evaluate(
        string elementCode,
        bool elementExists,
        bool duplicateInBatch,
        decimal? iri,
        decimal? cracking,
        decimal? rut,
        decimal? deflection,
        decimal? friction,
        bool calibrationStale)
    {
        var list = new List<Finding>();
        if (string.IsNullOrWhiteSpace(elementCode) || !elementExists)
            list.Add(new Finding(true, "رمز العنصر غير موجود في الجرد"));
        if (duplicateInBatch)
            list.Add(new Finding(true, "تكرار العنصر داخل الدفعة"));
        if (iri is null || iri < 0.4m || iri > 12m)
            list.Add(new Finding(true, "IRI خارج المدى 0.4–12"));
        else if (iri > 8m)
            list.Add(new Finding(false, "IRI مرتفع — قيمة شاذة محتملة"));
        if (cracking is null || cracking < 0 || cracking > 100)
            list.Add(new Finding(true, "نسبة التشقق خارج 0–100"));
        if (rut is null || rut < 0 || rut > 40)
            list.Add(new Finding(true, "عمق التخدد خارج 0–40 مم"));
        if (deflection is null || deflection < 0.05m || deflection > 3m)
            list.Add(new Finding(true, "الهبوط خارج 0.05–3 مم"));
        if (friction is null || friction < 10 || friction > 100)
            list.Add(new Finding(true, "الاحتكاك خارج 10–100"));
        if (calibrationStale)
            list.Add(new Finding(true, "معايرة الجهاز أقدم من سنة"));
        return list;
    }
}
