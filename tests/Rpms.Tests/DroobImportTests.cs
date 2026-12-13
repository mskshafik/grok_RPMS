using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Rpms.Domain;
using Rpms.Infrastructure.Data;
using Rpms.Infrastructure.Import;
using Rpms.Web.Data;
using Xunit;

namespace Rpms.Tests;

public class DroobImportTests
{
    [Fact]
    public void Catalog_replaces_demo_rows_is_idempotent_and_keeps_accounts()
    {
        var path = Path.Combine(Path.GetTempPath(), "rpms-droob-" + Guid.NewGuid().ToString("N") + ".db");
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=" + path).Options;
        try
        {
            using var db = new AppDbContext(options);
            db.Database.EnsureCreated();
            GeometrySchema.EnsureColumn(db);
            var admin = Account("admin", "keep-admin", "stamp-admin");
            db.Users.AddRange(
                admin,
                Account("manager", "keep-manager", "stamp-manager"),
                Account("engineer", "keep-engineer", "stamp-engineer"),
                Account("inspector", "keep-inspector", "stamp-inspector"),
                Account("viewer", "keep-viewer", "stamp-viewer"));
            db.SaveChanges();
            SeedDemoGraph(db, admin.Id);

            var first = DroobImporter.Apply(db, replaceExisting: true);
            Assert.True(first.Imported);
            Assert.Equal(22633, first.Elements);
            Assert.Equal(16, first.Municipalities);
            Assert.Equal(168, first.Districts);
            Assert.Equal(5, first.Sectors);
            Assert.Equal(249, first.Contracts);
            Assert.Equal(1, first.Plans);
            Assert.Equal(1, first.PlanItems);
            Assert.Equal(5, first.SkippedPlaceholders);
            Assert.Equal(3042, first.RegionBoundaries);
            Assert.Equal(600, first.StreetCenterlines);
            Assert.Equal(DroobBoundaries.SourceCrs, "EPSG:32638");
            Assert.Equal(DroobBoundaries.TargetCrs, "EPSG:4326");

            Assert.Equal(22633, db.Elements.Count());
            Assert.Equal(16, db.Municipalities.Count());
            Assert.Equal(168, db.Districts.Count());
            Assert.Equal(5, db.Sectors.Count());
            Assert.Equal(249, db.Contracts.Count());
            Assert.Equal(1, db.PlanItems.Count());
            Assert.DoesNotContain(db.Elements, e => e.Code.StartsWith("DEMO") || e.Code.StartsWith("R-000"));
            Assert.Equal(0, db.WorkOrders.Count());
            Assert.Equal(0, db.Inspections.Count());
            Assert.Equal(0, db.Elements.Count(e => e.GeoJson != "" && e.Lat == 0 && e.Lng == 0));

            var junction = db.Elements.Include(e => e.Municipality).Include(e => e.District).Single(e => e.Code == "34083622");
            Assert.Equal("g_i_34083622", NotesValue(junction.Notes, "eid"));
            Assert.Equal("تقاطع 083 × 622", junction.Name);
            Assert.Equal(ElementKind.Intersection, junction.Kind);
            Assert.Equal(44m, junction.Udi);
            Assert.Equal(CondBand.Acceptable, junction.Band);
            Assert.Equal(CondSource.Gis, junction.Source);
            Assert.Equal("نمار", junction.Municipality!.Name);
            Assert.Equal("طويق", junction.District!.Name);
            Assert.Equal("", junction.GeoJson);

            var region = db.Elements.Single(e => e.Code == "340102");
            Assert.Contains("\"Polygon\"", region.GeoJson);
            var (lon, lat) = FirstCoordinate(region.GeoJson);
            Assert.InRange(lon, 46, 48);
            Assert.InRange(lat, 24, 26);
            Assert.InRange(region.Lat, 24, 26);
            Assert.InRange(region.Lng, 46, 48);

            var street = db.Elements.Single(e => e.Code == "350101020M");
            Assert.Contains("\"LineString\"", street.GeoJson);
            Assert.Contains("eid=g_s_350101020M", street.Notes);
            var (streetLon, streetLat) = FirstCoordinate(street.GeoJson);
            Assert.InRange(streetLon, 46, 48);
            Assert.InRange(streetLat, 24, 26);

            var parented = db.Elements.Single(e => e.Code == "340101N44M");
            Assert.Equal("340101", NotesValue(parented.Notes, "parent"));
            Assert.Equal("", parented.GeoJson);

            var length = db.Elements.Single(e => e.Code == "341010Q87M");
            Assert.Equal(3.3335m, length.LengthKm);

            var contract = db.Contracts.Single(c => c.Number == "01006");
            Assert.Equal("شبه الجزيرة", contract.Contractor);
            Assert.False(contract.IsClosed);
            Assert.Equal(new DateTime(2015, 1, 1), contract.StartDate);
            Assert.Equal(new DateTime(2099, 12, 31), contract.EndDate);
            Assert.Contains("end=open", contract.Notes);
            Assert.True(db.Contracts.Single(c => c.Number == "ZW").IsClosed);

            var item = db.PlanItems.Include(i => i.Element).Include(i => i.Plan).Single();
            Assert.Equal("390185465M", item.Element!.Code);
            Assert.Equal(2026, item.Plan!.Year);
            Assert.Equal(202510m, item.Cost);
            Assert.Equal(TreatKind.MillOverlay, item.Treatment);
            Assert.Equal(ItemStatus.Proposed, item.Status);
            Assert.Equal(admin.Id, item.CreatedByUserId);

            Assert.Equal(5, db.Users.Count());
            Assert.Equal("keep-admin", db.Users.Single(u => u.UserName == "admin").PasswordHash);
            Assert.Equal("stamp-admin", db.Users.Single(u => u.UserName == "admin").SecurityStamp);
            Assert.Equal("keep-viewer", db.Users.Single(u => u.UserName == "viewer").PasswordHash);
            int regionId = region.Id;

            var second = DroobImporter.Apply(db);
            Assert.False(second.Imported);
            Assert.Equal(22633, db.Elements.Count());
            Assert.Equal(249, db.Contracts.Count());
            Assert.Equal(1, db.PlanItems.Count());
            Assert.Equal(regionId, db.Elements.Single(e => e.Code == "340102").Id);
            Assert.Equal(1, db.Activities.Count(a => a.EntityId == DroobImporter.StampValue));
            Assert.Equal(3042, db.Elements.Count(e => e.Kind == ElementKind.Region && e.GeoJson.Contains("Polygon")));
            Assert.Equal(600, db.Elements.Count(e => e.GeoJson.Contains("LineString")));

            db.WorkOrders.Add(new WorkOrder { Number = "WO-LIVE", Title = "أمر حي", ElementId = regionId, CreatedAt = new DateTime(2026, 6, 1), CreatedByUserId = admin.Id });
            db.Inspections.Add(new Inspection { ElementId = regionId, Pci = 80, Band = CondBand.Good, InspectedAt = new DateTime(2026, 6, 2), SampleAreaM2 = 225 });
            db.Complaints.Add(new Complaint { Number = "BL-LIVE", Title = "بلاغ حي", ElementId = regionId, CreatedAt = new DateTime(2026, 6, 3), SlaDays = 3 });
            var stamp = db.Settings.Single(s => s.Key == DroobImporter.StampKey);
            stamp.Value = "droob-stale-stamp";
            db.SaveChanges();

            var guarded = DroobImporter.Apply(db);
            Assert.False(guarded.Imported);
            Assert.True(guarded.PreservedOperationalData);
            Assert.Equal(1, db.WorkOrders.Count());
            Assert.Equal("WO-LIVE", db.WorkOrders.Single().Number);
            Assert.Equal(1, db.Inspections.Count());
            Assert.Equal(1, db.Complaints.Count());
            Assert.Equal(22633, db.Elements.Count());
            Assert.Equal(regionId, db.Elements.Single(e => e.Code == "340102").Id);
            Assert.Equal("droob-stale-stamp", db.Settings.Single(s => s.Key == DroobImporter.StampKey).Value);
        }
        finally
        {
            TryDelete(path);
        }
    }

    [Fact]
    public void Populated_database_is_not_cleared_when_the_stamp_is_stale()
    {
        var path = Path.Combine(Path.GetTempPath(), "rpms-guard-" + Guid.NewGuid().ToString("N") + ".db");
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=" + path).Options;
        try
        {
            using var db = new AppDbContext(options);
            db.Database.EnsureCreated();
            var sector = new Sector { Name = "قطاع قائم" };
            db.Sectors.Add(sector);
            db.SaveChanges();
            var muni = new Municipality { Name = "بلدية قائمة", SectorId = sector.Id };
            db.Municipalities.Add(muni);
            db.SaveChanges();
            var element = new NetworkElement
            {
                Code = "LIVE-1",
                Name = "طريق قائم",
                Kind = ElementKind.Section,
                MunicipalityId = muni.Id,
                SectorId = sector.Id,
                AreaM2 = 100,
                Udi = 70
            };
            db.Elements.Add(element);
            db.SaveChanges();
            db.WorkOrders.Add(new WorkOrder { Number = "WO-KEEP", Title = "أمر", ElementId = element.Id, CreatedAt = new DateTime(2026, 6, 1), CreatedByUserId = 1 });
            db.Inspections.Add(new Inspection { ElementId = element.Id, Pci = 70, Band = CondBand.Good, InspectedAt = new DateTime(2026, 6, 2), SampleAreaM2 = 225 });
            db.Complaints.Add(new Complaint { Number = "BL-KEEP", Title = "بلاغ", ElementId = element.Id, CreatedAt = new DateTime(2026, 6, 3), SlaDays = 2 });
            db.Settings.Add(new SettingEntry { Key = DroobImporter.StampKey, Value = "droob-old" });
            db.SaveChanges();
            int elementId = element.Id;

            var result = DroobImporter.Apply(db);
            Assert.False(result.Imported);
            Assert.True(result.PreservedOperationalData);
            Assert.Equal("LIVE-1", db.Elements.Single().Code);
            Assert.Equal(elementId, db.Elements.Single().Id);
            Assert.Equal(1, db.WorkOrders.Count());
            Assert.Equal(1, db.Inspections.Count());
            Assert.Equal(1, db.Complaints.Count());
            Assert.Equal("droob-old", db.Settings.Single(s => s.Key == DroobImporter.StampKey).Value);
        }
        finally
        {
            TryDelete(path);
        }
    }

    [Fact]
    public void Accounts_are_created_once_and_not_overwritten()
    {
        var path = Path.Combine(Path.GetTempPath(), "rpms-accounts-" + Guid.NewGuid().ToString("N") + ".db");
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=" + path).Options;
        try
        {
            using var db = new AppDbContext(options);
            db.Database.EnsureCreated();
            ReferenceSeed.Ensure(db);
            ReferenceSeed.Ensure(db);
            Assert.Equal(5, db.Users.Count());
            var admin = db.Users.Single(u => u.UserName == "admin");
            var hasher = new PasswordHasher<AppUser>();
            Assert.Equal(PasswordVerificationResult.Success, hasher.VerifyHashedPassword(admin, admin.PasswordHash, "Admin@123"));
            admin.FullName = "اسم معدّل";
            admin.PasswordHash = "locked";
            db.SaveChanges();
            ReferenceSeed.Ensure(db);
            var again = db.Users.Single(u => u.UserName == "admin");
            Assert.Equal("اسم معدّل", again.FullName);
            Assert.Equal("locked", again.PasswordHash);
            Assert.Equal(7, db.UnitPrices.Count());
        }
        finally
        {
            TryDelete(path);
        }
    }

    [Fact]
    public void Catalog_keys_fit_sql_server_index_columns_and_geojson_stays_unbounded()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=localhost;Database=RpmsSchemaCheck;Trusted_Connection=True;TrustServerCertificate=True")
            .Options;
        using var db = new AppDbContext(options);
        int codeMax = db.Model.FindEntityType(typeof(NetworkElement))!.FindProperty(nameof(NetworkElement.Code))!.GetMaxLength()!.Value;
        int contractMax = db.Model.FindEntityType(typeof(Contract))!.FindProperty(nameof(Contract.Number))!.GetMaxLength()!.Value;
        Assert.True(codeMax >= 10 && codeMax <= 450);
        Assert.True(contractMax >= 6 && contractMax <= 450);
        var script = db.Database.GenerateCreateScript();
        Assert.Contains("[GeoJson] nvarchar(max) NOT NULL", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("[LengthKm] decimal(18,4)", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("nvarchar(max)", GeometrySchema.SqlServerAddColumn, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("TEXT", GeometrySchema.SqliteAddColumn, StringComparison.Ordinal);
    }

    static AppUser Account(string name, string hash, string stamp) => new()
    {
        UserName = name,
        FullName = name,
        PasswordHash = hash,
        SecurityStamp = stamp,
        Role = AppRole.Viewer,
        IsActive = true,
        CreatedAt = new DateTime(2026, 1, 1)
    };

    static void SeedDemoGraph(AppDbContext db, int userId)
    {
        var sector = new Sector { Name = "قطاع تجريبي" };
        db.Sectors.Add(sector);
        db.SaveChanges();
        var muni = new Municipality { Name = "تجريبي", SectorId = sector.Id, CenterLat = 24.6, CenterLng = 46.7 };
        db.Municipalities.Add(muni);
        db.SaveChanges();
        var district = new District { Name = "حي تجريبي", MunicipalityId = muni.Id };
        db.Districts.Add(district);
        db.SaveChanges();
        var element = new NetworkElement
        {
            Code = "DEMO-01",
            Name = "مقطع تجريبي",
            Kind = ElementKind.Section,
            Class = RoadClass.B,
            MunicipalityId = muni.Id,
            DistrictId = district.Id,
            SectorId = sector.Id,
            LengthKm = 1,
            WidthM = 10,
            AreaM2 = 1000,
            Lat = 24.6,
            Lng = 46.7
        };
        var other = new NetworkElement
        {
            Code = "R-0005",
            Name = "طريق تجريبي قديم",
            Kind = ElementKind.Section,
            Class = RoadClass.C,
            MunicipalityId = muni.Id,
            SectorId = sector.Id
        };
        db.Elements.AddRange(element, other);
        db.SaveChanges();
        db.Lanes.Add(new Lane { ElementId = element.Id, Number = 1, WidthM = 3.5m });
        db.Samples.Add(new SampleUnit { ElementId = element.Id, Code = "S1" });
        var inspection = new Inspection { ElementId = element.Id, Pci = 50, Band = CondBand.Poor, InspectedAt = new DateTime(2026, 1, 2), SampleAreaM2 = 225 };
        inspection.Distresses.Add(new Distress { Code = 1, Severity = "L", Quantity = 1, Unit = "m2" });
        db.Inspections.Add(inspection);
        var asset = new RoadAsset { ElementId = element.Id, Kind = AssetKind.Sign, Code = "AST", Name = "لوحة" };
        asset.Checks.Add(new AssetCheck { At = new DateTime(2026, 1, 3), Current = AssetState.Good });
        db.Assets.Add(asset);
        db.Teams.Add(new FieldTeam { Name = "فريق", MunicipalityId = muni.Id });
        var contract = new Contract { Number = "C-DEMO", Title = "عقد تجريبي", Contractor = "مقاول", StartDate = new DateTime(2026, 1, 1), EndDate = new DateTime(2026, 12, 31) };
        db.Contracts.Add(contract);
        db.SaveChanges();
        db.Assignments.Add(new Assignment { ContractId = contract.Id, ElementId = element.Id, StartDate = contract.StartDate, EndDate = contract.EndDate });
        db.Complaints.Add(new Complaint { Number = "BL-DEMO", Title = "بلاغ", ElementId = element.Id, CreatedAt = new DateTime(2026, 1, 4), SlaDays = 3 });
        var order = new WorkOrder { Number = "WO-DEMO", Title = "أمر", ElementId = element.Id, ContractId = contract.Id, CreatedAt = new DateTime(2026, 1, 5), CreatedByUserId = userId };
        order.Costs.Add(new CostLine { Kind = CostKind.Labor, Description = "عمل", Quantity = 1, Unit = "يوم", UnitCost = 10, Total = 10 });
        db.WorkOrders.Add(order);
        var plan = new AnnualPlan { Year = 2024, Title = "خطة قديمة", TotalBudget = 10 };
        db.Plans.Add(plan);
        db.SaveChanges();
        db.PlanItems.Add(new PlanItem { PlanId = plan.Id, ElementId = element.Id, Treatment = TreatKind.Patching, CreatedByUserId = userId, CreatedAt = new DateTime(2026, 1, 6) });
        db.MunicipalityBudgets.Add(new MunicipalityBudget { PlanId = plan.Id, MunicipalityId = muni.Id, Amount = 10 });
        db.Schedules.Add(new PreventiveSchedule { ElementId = element.Id, Title = "دوري", NextDue = new DateTime(2026, 2, 1) });
        var batch = new SurveyBatch { Number = "SB-DEMO", Title = "مسح", SurveyDate = new DateTime(2026, 1, 1), ImportedByUserId = userId, ImportedAt = new DateTime(2026, 1, 1) };
        db.Batches.Add(batch);
        db.SaveChanges();
        var reading = new SurveyReading { BatchId = batch.Id, ElementId = element.Id, ElementCode = element.Code, IsValid = true };
        db.Readings.Add(reading);
        db.SaveChanges();
        db.PcrSnapshots.Add(new PcrSnapshot { ElementId = element.Id, ReadingId = reading.Id, ComputedAt = new DateTime(2026, 1, 1), Pcr = 70 });
        db.SaveChanges();
    }

    static string NotesValue(string notes, string key)
    {
        foreach (var part in notes.Split(';'))
        {
            var pair = part.Split('=', 2);
            if (pair.Length == 2 && pair[0] == key) return pair[1];
        }
        return "";
    }

    static (double Lon, double Lat) FirstCoordinate(string geoJson)
    {
        using var doc = JsonDocument.Parse(geoJson);
        var geometry = doc.RootElement.GetProperty("geometry");
        var coords = geometry.GetProperty("coordinates");
        var point = geometry.GetProperty("type").GetString() == "Polygon" ? coords[0][0] : coords[0];
        return (point[0].GetDouble(), point[1].GetDouble());
    }

    static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (IOException) { }
    }
}
