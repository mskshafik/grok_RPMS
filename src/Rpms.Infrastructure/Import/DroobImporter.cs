using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Rpms.Domain;
using Rpms.Infrastructure.Data;

namespace Rpms.Infrastructure.Import;

public sealed class DroobImportResult
{
    public bool Imported { get; init; }
    /// <summary>
    /// True when the stamp was stale but Elements already had rows, so nothing was deleted.
    /// Production startup leaves this path on. A full replace is <see cref="DroobImporter.Apply"/> with replaceExisting: true.
    /// </summary>
    public bool PreservedOperationalData { get; init; }
    public int Elements { get; init; }
    public int Municipalities { get; init; }
    public int Districts { get; init; }
    public int Sectors { get; init; }
    public int Contracts { get; init; }
    public int Plans { get; init; }
    public int PlanItems { get; init; }
    public int RegionBoundaries { get; init; }
    public int StreetCenterlines { get; init; }
    public int CentroidsFilled { get; init; }
    public int SkippedPlaceholders { get; init; }
}

/// <summary>
/// Loads the Droob operational export when the catalog stamp is not current.
/// NetworkElement.Code keeps the source code so a later boundary file joins on it.
/// Notes keep eid=&lt;source ElementId&gt; and parent=&lt;region code&gt;.
/// ClearOperational runs only for an empty Elements table, or when replaceExisting is true.
/// A stamp change on a database that already has network rows does not delete work orders,
/// inspections, complaints, or the network.
/// </summary>
public static class DroobImporter
{
    public const string StampKey = "import.droob.stamp";
    public const string StampValue = "droob-2026-12-13-geo";
    public const string GisKey = "Code";

    const int BatchSize = 800;
    static readonly DateTime ExportedAt = new(2026, 12, 13);
    static readonly DateTime OpenEnded = new(2099, 12, 31);

    static readonly Dictionary<string, string> SectorByMunicipality = new(StringComparer.Ordinal)
    {
        ["43"] = "قطاع الشمال", ["44"] = "قطاع الشمال",
        ["37"] = "قطاع الشرق", ["39"] = "قطاع الشرق", ["51"] = "قطاع الشرق",
        ["34"] = "قطاع الغرب", ["38"] = "قطاع الغرب", ["45"] = "قطاع الغرب",
        ["46"] = "قطاع الجنوب", ["47"] = "قطاع الجنوب", ["49"] = "قطاع الجنوب",
        ["35"] = "قطاع الوسط", ["36"] = "قطاع الوسط", ["41"] = "قطاع الوسط",
        ["42"] = "قطاع الوسط", ["48"] = "قطاع الوسط"
    };

    public static bool IsCurrent(AppDbContext db) =>
        db.Settings.AsNoTracking().Any(s => s.Key == StampKey && s.Value == StampValue);

    /// <param name="replaceExisting">
    /// When false (startup), a database that already contains network elements is left untouched,
    /// including its work orders, inspections, and complaints. Pass true only to wipe and reload the catalog.
    /// </param>
    public static DroobImportResult Apply(AppDbContext db, bool replaceExisting = false)
    {
        ArgumentNullException.ThrowIfNull(db);
        db.Database.SetCommandTimeout(180);
        if (IsCurrent(db)) return new DroobImportResult { Imported = false };
        // Do this before reading the catalog. A stale stamp must not parse or replace a live network.
        if (!replaceExisting && db.Elements.Any())
            return new DroobImportResult { Imported = false, PreservedOperationalData = true };

        var elements = DroobCatalog.Elements();
        var contracts = DroobCatalog.Contracts();
        var plans = DroobCatalog.Plans();
        var bounds = DroobBoundaries.Current;
        var strategy = db.Database.CreateExecutionStrategy();
        DroobImportResult? result = null;
        strategy.Execute(() => result = Write(db, elements, contracts, plans, bounds, replaceExisting));
        return result ?? new DroobImportResult { Imported = false };
    }

    static DroobImportResult Write(
        AppDbContext db,
        List<ElementRow> elements,
        List<ContractRow> contracts,
        List<PlanRow> plans,
        BoundaryPack bounds,
        bool replaceExisting)
    {
        using var tx = db.Database.BeginTransaction();
        db.ChangeTracker.Clear();
        if (IsCurrent(db))
        {
            tx.Commit();
            return new DroobImportResult { Imported = false };
        }

        // Stamp drift on a live database must not call ClearOperational.
        // An empty catalog (first boot) still imports. Operators opt in to a destructive reload.
        if (!replaceExisting && db.Elements.Any())
        {
            tx.Commit();
            return new DroobImportResult { Imported = false, PreservedOperationalData = true };
        }

        int userId = db.Users.Where(u => u.UserName == "admin").Select(u => u.Id).FirstOrDefault();
        if (userId == 0)
            userId = db.Users.OrderBy(u => u.Id).Select(u => u.Id).FirstOrDefault();
        if (userId == 0)
            throw new InvalidOperationException("Create the login accounts before importing the Droob catalog.");

        ClearOperational(db);
        var kept = elements.Where(e => !e.IsPlaceholder).ToList();
        var duplicate = kept.GroupBy(e => e.Code).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
            throw new InvalidOperationException("Duplicate element code: " + duplicate.Key);

        var sectorIds = SaveSectors(db, kept);
        var municipalities = SaveMunicipalities(db, kept, bounds, sectorIds);
        var districts = SaveDistricts(db, kept, bounds, municipalities);
        db.ChangeTracker.Clear();

        var built = BuildElements(kept, bounds, municipalities, districts, sectorIds);
        AddBatched(db, built.Elements);
        var idByCode = built.Elements.ToDictionary(e => e.Code, e => e.Id);
        int contractCount = SaveContracts(db, contracts);
        var planCounts = SavePlans(db, plans, idByCode, userId);
        Stamp(db, userId, built.Elements.Count, contractCount);
        db.SaveChanges();
        tx.Commit();

        return new DroobImportResult
        {
            Imported = true,
            Elements = built.Elements.Count,
            Municipalities = municipalities.Count,
            Districts = districts.Count,
            Sectors = sectorIds.Count,
            Contracts = contractCount,
            Plans = planCounts.Plans,
            PlanItems = planCounts.Items,
            RegionBoundaries = built.Regions,
            StreetCenterlines = built.Streets,
            CentroidsFilled = built.Centroids,
            SkippedPlaceholders = elements.Count - kept.Count
        };
    }

    static Dictionary<string, int> SaveSectors(AppDbContext db, List<ElementRow> rows)
    {
        var names = rows.Select(r => SectorName(r.MunicNo)).Distinct().OrderBy(n => n).ToList();
        var sectors = names.Select(name => new Sector { Name = name }).ToList();
        db.Sectors.AddRange(sectors);
        db.SaveChanges();
        return sectors.ToDictionary(s => s.Name, s => s.Id);
    }

    static Dictionary<string, Municipality> SaveMunicipalities(AppDbContext db, List<ElementRow> rows, BoundaryPack bounds, Dictionary<string, int> sectorIds)
    {
        var codes = rows.Select(r => r.MunicNo).Distinct().OrderBy(c => int.Parse(c, CultureInfo.InvariantCulture)).ToList();
        var map = new Dictionary<string, Municipality>(codes.Count);
        foreach (var code in codes)
        {
            bounds.Municipalities.TryGetValue(code, out var shape);
            var muni = new Municipality
            {
                Name = string.IsNullOrWhiteSpace(shape?.Name) ? "بلدية " + code : shape!.Name,
                SectorId = sectorIds[SectorName(code)],
                CenterLat = shape?.Lat ?? 0,
                CenterLng = shape?.Lng ?? 0
            };
            map[code] = muni;
        }
        db.Municipalities.AddRange(map.Values);
        db.SaveChanges();
        return map;
    }

    static Dictionary<string, District> SaveDistricts(AppDbContext db, List<ElementRow> rows, BoundaryPack bounds, Dictionary<string, Municipality> municipalities)
    {
        var owner = new Dictionary<string, string>();
        foreach (var row in rows)
        {
            if (row.DistrictNo.Length == 0 || !municipalities.ContainsKey(row.MunicNo)) continue;
            owner.TryAdd(row.DistrictNo, row.MunicNo);
        }
        var map = new Dictionary<string, District>(owner.Count);
        foreach (var pair in owner.OrderBy(p => p.Key))
        {
            bounds.Districts.TryGetValue(pair.Key, out var named);
            var district = new District
            {
                Name = string.IsNullOrWhiteSpace(named?.Name) ? pair.Key : named!.Name,
                MunicipalityId = municipalities[pair.Value].Id
            };
            map[pair.Key] = district;
        }
        db.Districts.AddRange(map.Values);
        db.SaveChanges();
        return map;
    }

    static BuiltElements BuildElements(
        List<ElementRow> rows,
        BoundaryPack bounds,
        Dictionary<string, Municipality> municipalities,
        Dictionary<string, District> districts,
        Dictionary<string, int> sectorIds)
    {
        var list = new List<NetworkElement>(rows.Count);
        int regions = 0, streets = 0, centroids = 0;
        foreach (var row in rows.OrderBy(r => r.Code, StringComparer.Ordinal))
        {
            decimal? udi = DecOrNull(row.UdiValue, 2);
            var element = new NetworkElement
            {
                Code = row.Code,
                Name = row.Name,
                Kind = KindOf(row.ElementType),
                Class = ClassOf(row.RoadClass),
                Surface = row.SurfaceType.Equals("EARTH", StringComparison.OrdinalIgnoreCase) ? SurfaceKind.Unpaved : SurfaceKind.Asphalt,
                Status = OpStatus.Active,
                MunicipalityId = municipalities[row.MunicNo].Id,
                DistrictId = row.DistrictNo.Length > 0 && districts.TryGetValue(row.DistrictNo, out var district) ? district.Id : null,
                SectorId = sectorIds[SectorName(row.MunicNo)],
                LengthKm = Dec(row.LengthKm, 4),
                WidthM = Dec(row.WidthM, 2),
                AreaM2 = Dec(row.AreaM2, 2),
                Lat = Coord(row.Lat),
                Lng = Coord(row.Lon),
                Udi = udi,
                Band = BandOf(row.Condition, udi),
                Source = udi.HasValue || row.Condition.Length > 0 ? CondSource.Gis : CondSource.None,
                LastSurveyAt = ParseDate(row.UdiDate),
                Notes = NotesFor(row)
            };
            if (bounds.Regions.TryGetValue(row.Code, out var area) && area.Ring.Count >= 4)
            {
                element.GeoJson = DroobBoundaries.Polygon(element.Kind.ToString(), element.WidthM, element.LengthKm, element.AreaM2, area.Ring);
                regions++;
                centroids += FillCentroid(element, area.Lat, area.Lng);
            }
            else if (bounds.Streets.TryGetValue(row.Code, out var line) && line.Line.Count >= 2)
            {
                element.GeoJson = DroobBoundaries.Line(element.Kind.ToString(), element.WidthM, element.LengthKm, element.AreaM2, line.Line);
                streets++;
                centroids += FillCentroid(element, line.Lat, line.Lng);
            }
            list.Add(element);
        }
        return new BuiltElements(list, regions, streets, centroids);
    }

    static int FillCentroid(NetworkElement element, double lat, double lng)
    {
        if (element.Lat != 0 || element.Lng != 0 || lat == 0 || lng == 0) return 0;
        element.Lat = lat;
        element.Lng = lng;
        return 1;
    }

    static int SaveContracts(AppDbContext db, List<ContractRow> rows)
    {
        var contracts = new List<Contract>(rows.Count);
        foreach (var row in rows.OrderBy(r => r.ContractCode, StringComparer.Ordinal))
        {
            var start = ParseDate(row.StartDate);
            var end = ParseDate(row.EndDate);
            bool closed = row.Active switch
            {
                "N" => true,
                "A" or "Y" => false,
                _ => end is not null && end.Value.Date < ExportedAt
            };
            var startDate = start ?? end ?? new DateTime(2000, 1, 1);
            var endDate = end ?? (closed ? startDate : OpenEnded);
            if (endDate < startDate) endDate = startDate;
            var notes = $"type={row.ContractType};contractor={row.ContractorCode};active={row.Active};no={row.ContractNo}";
            if (row.Munic.Length > 0) notes += ";munic=" + row.Munic;
            if (end is null) notes += closed ? ";end=unknown" : ";end=open";
            contracts.Add(new Contract
            {
                Number = row.ContractCode,
                Title = row.Name.Length == 0 ? row.ContractCode : row.Name,
                Contractor = row.ContractorName.Length == 0 ? (row.ContractorCode.Length == 0 ? "—" : row.ContractorCode) : row.ContractorName,
                StartDate = startDate,
                EndDate = endDate,
                Value = 0,
                IsClosed = closed,
                Notes = notes
            });
        }
        AddBatched(db, contracts);
        return contracts.Count;
    }

    static (int Plans, int Items) SavePlans(AppDbContext db, List<PlanRow> rows, Dictionary<string, int> idByCode, int userId)
    {
        var linked = rows.Where(r => idByCode.ContainsKey(r.ElementCode)).ToList();
        if (linked.Count == 0) return (0, 0);
        int plans = 0, items = 0;
        foreach (var group in linked.GroupBy(r => int.Parse(r.PlanYear, CultureInfo.InvariantCulture)))
        {
            var plan = new AnnualPlan
            {
                Year = group.Key,
                Title = "خطة الصيانة السنوية " + group.Key,
                TotalBudget = group.Sum(r => Dec(r.EstCost, 2))
            };
            db.Plans.Add(plan);
            db.SaveChanges();
            plans++;
            var planItems = group.Select(row => new PlanItem
            {
                PlanId = plan.Id,
                ElementId = idByCode[row.ElementCode],
                Treatment = Treatment(row.WorkType),
                AreaM2 = Dec(row.AreaM2, 2),
                UnitPrice = Dec(row.UnitCost, 2),
                Cost = Dec(row.EstCost, 2),
                ConditionAtPlan = DecOrNull(row.UdiAtPlan, 2),
                Priority = Dec(row.Priority, 2),
                Status = PlanStatus(row.Status),
                CreatedByUserId = userId,
                CreatedAt = ExportedAt
            }).ToList();
            db.PlanItems.AddRange(planItems);
            db.SaveChanges();
            items += planItems.Count;
        }
        return (plans, items);
    }

    static void Stamp(AppDbContext db, int userId, int elements, int contracts)
    {
        var row = db.Settings.FirstOrDefault(s => s.Key == StampKey);
        if (row is null) db.Settings.Add(new SettingEntry { Key = StampKey, Value = StampValue });
        else row.Value = StampValue;
        db.Activities.Add(new ActivityEntry
        {
            UserId = userId,
            UserName = "النظام",
            Action = "استيراد",
            Entity = "كتالوج دروب",
            EntityId = StampValue,
            Details = $"{elements} عنصر و{contracts} عقد. مفتاح الربط الجغرافي: {GisKey}",
            At = ExportedAt
        });
    }

    static void AddBatched<T>(AppDbContext db, List<T> rows) where T : class
    {
        for (int i = 0; i < rows.Count; i += BatchSize)
        {
            int count = Math.Min(BatchSize, rows.Count - i);
            var slice = new List<T>(count);
            for (int j = 0; j < count; j++) slice.Add(rows[i + j]);
            db.Set<T>().AddRange(slice);
            db.SaveChanges();
            db.ChangeTracker.Clear();
        }
    }

    /// <summary>
    /// Deletes the network and every operational row that hangs off it.
    /// Callers must already have decided this is an empty catalog or an explicit replace.
    /// </summary>
    static void ClearOperational(AppDbContext db)
    {
        db.CostLines.ExecuteDelete();
        db.AssetChecks.ExecuteDelete();
        db.Distresses.ExecuteDelete();
        db.PcrSnapshots.ExecuteDelete();
        db.Readings.ExecuteDelete();
        db.WorkOrders.ExecuteDelete();
        db.Complaints.ExecuteDelete();
        db.PlanItems.ExecuteDelete();
        db.MunicipalityBudgets.ExecuteDelete();
        db.Schedules.ExecuteDelete();
        db.Assignments.ExecuteDelete();
        db.Inspections.ExecuteDelete();
        db.Lanes.ExecuteDelete();
        db.Samples.ExecuteDelete();
        db.Assets.ExecuteDelete();
        db.Elements.ExecuteDelete();
        db.Batches.ExecuteDelete();
        db.Contracts.ExecuteDelete();
        db.Plans.ExecuteDelete();
        db.Teams.ExecuteDelete();
        db.Districts.ExecuteDelete();
        db.Municipalities.ExecuteDelete();
        db.Sectors.ExecuteDelete();
    }

    static string SectorName(string munic) =>
        SectorByMunicipality.TryGetValue(munic, out var name) ? name : "قطاع الوسط";

    static string NotesFor(ElementRow row)
    {
        var note = "eid=" + row.ElementId;
        if (row.ParentId.Length > 0)
        {
            var parent = row.ParentId.Split('_')[^1];
            if (parent.Length > 0) note += ";parent=" + parent;
        }
        return note;
    }

    static ElementKind KindOf(string value) => value switch
    {
        "INTERSECTION" => ElementKind.Intersection,
        "REGION" => ElementKind.Region,
        "SECONDARY" => ElementKind.LocalStreet,
        _ => ElementKind.Section
    };

    static RoadClass ClassOf(string value) => value switch
    {
        "A" => RoadClass.A,
        "B" => RoadClass.B,
        "C" => RoadClass.C,
        _ => RoadClass.D
    };

    static CondBand BandOf(string condition, decimal? udi) => condition switch
    {
        "EXCELLENT" => CondBand.Excellent,
        "GOOD" => CondBand.Good,
        "FAIR" => CondBand.Acceptable,
        "POOR" => CondBand.Poor,
        _ => Bands.Of(udi)
    };

    static TreatKind Treatment(string work) => work.Trim().ToUpperInvariant() switch
    {
        "CRACK_SEALING" => TreatKind.CrackSeal,
        "PATCHING" => TreatKind.Patching,
        "RESURFACING" => TreatKind.MillOverlay,
        "RECONSTRUCTION" => TreatKind.Reconstruction,
        "PREVENTIVE" => TreatKind.Preventive,
        "THIN_OVERLAY" or "OVERLAY" => TreatKind.ThinOverlay,
        _ => TreatKind.Monitor
    };

    static ItemStatus PlanStatus(string status) => status.Trim().ToUpperInvariant() switch
    {
        "APPROVED" => ItemStatus.Approved,
        "IN_EXECUTION" or "IN_PROGRESS" => ItemStatus.InExecution,
        "EXECUTED" or "COMPLETED" => ItemStatus.Executed,
        "REJECTED" => ItemStatus.Rejected,
        _ => ItemStatus.Proposed
    };

    static decimal Dec(string value, int scale) =>
        string.IsNullOrWhiteSpace(value) ? 0m : Math.Round(decimal.Parse(value, CultureInfo.InvariantCulture), scale, MidpointRounding.AwayFromZero);

    static decimal? DecOrNull(string value, int scale) =>
        string.IsNullOrWhiteSpace(value) ? null : Math.Round(decimal.Parse(value, CultureInfo.InvariantCulture), scale, MidpointRounding.AwayFromZero);

    static double Coord(string value) =>
        string.IsNullOrWhiteSpace(value) ? 0d : double.Parse(value, CultureInfo.InvariantCulture);

    static DateTime? ParseDate(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var text = value.Length >= 10 ? value[..10] : value;
        return DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
    }

    sealed record BuiltElements(List<NetworkElement> Elements, int Regions, int Streets, int Centroids);
}
