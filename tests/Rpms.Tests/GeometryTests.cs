using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Rpms.Domain;
using Rpms.Infrastructure.Data;
using Xunit;

namespace Rpms.Tests;

public class GeometryTests
{
    [Theory]
    [InlineData(ElementKind.Section, "LineString")]
    [InlineData(ElementKind.LocalStreet, "LineString")]
    [InlineData(ElementKind.Region, "Polygon")]
    [InlineData(ElementKind.Intersection, "Polygon")]
    public void Each_kind_serializes_a_geojson_feature(ElementKind kind, string geometryType)
    {
        var json = RoadGeometry.Build(kind, "R-0005", 24.49, 46.78, 3.6m, 12m, kind == ElementKind.Intersection ? 8600m : 43200m, RoadClass.C);
        using var doc = JsonDocument.Parse(json);
        Assert.Equal("Feature", doc.RootElement.GetProperty("type").GetString());
        Assert.Equal(geometryType, doc.RootElement.GetProperty("geometry").GetProperty("type").GetString());
        Assert.Equal(kind.ToString(), doc.RootElement.GetProperty("properties").GetProperty("kind").GetString());
        Assert.Equal(12, doc.RootElement.GetProperty("properties").GetProperty("widthM").GetDouble());
    }

    [Fact]
    public void Section_centerline_matches_length_and_stays_on_its_anchor()
    {
        const double lat = 24.713, lng = 46.675;
        var json = RoadGeometry.Build(ElementKind.Section, "R-0002", lat, lng, 3.1m, 20m, 0m, RoadClass.A);
        var line = Line(json);
        Assert.True(line.Count >= 2);
        double length = 0;
        double latSum = 0, lngSum = 0;
        for (int i = 0; i < line.Count; i++)
        {
            latSum += line[i].Lat;
            lngSum += line[i].Lng;
            if (i > 0) length += Meters(line[i - 1].Lat, line[i - 1].Lng, line[i].Lat, line[i].Lng);
        }
        Assert.InRange(length, 3000, 3200);
        Assert.InRange(latSum / line.Count, lat - 0.004, lat + 0.004);
        Assert.InRange(lngSum / line.Count, lng - 0.004, lng + 0.004);
    }

    [Fact]
    public void Region_polygon_is_closed_and_covers_the_zone_footprint()
    {
        var json = RoadGeometry.Build(ElementKind.Region, "Z-01", 24.82, 46.70, 6.5m, 8m, 52000m, RoadClass.C);
        var ring = Ring(json);
        Assert.Equal(ring[0].Lng, ring[^1].Lng);
        Assert.Equal(ring[0].Lat, ring[^1].Lat);
        double target = RoadGeometry.ZoneFootprintM2(6.5m, 8m, 52000m);
        Assert.InRange(target, 450_000, 2_400_000);
        Assert.InRange(AreaM2(ring), target * 0.9, target * 1.1);
    }

    [Fact]
    public void Intersection_footprint_is_distinct_from_a_road_centerline()
    {
        var road = RoadGeometry.Build(ElementKind.Section, "INT-02", 24.73, 46.77, 0m, 0m, 8600m);
        var junction = RoadGeometry.Build(ElementKind.Intersection, "INT-02", 24.73, 46.77, 0m, 0m, 8600m);
        using var roadDoc = JsonDocument.Parse(road);
        using var junctionDoc = JsonDocument.Parse(junction);
        Assert.Equal("LineString", roadDoc.RootElement.GetProperty("geometry").GetProperty("type").GetString());
        Assert.Equal("Polygon", junctionDoc.RootElement.GetProperty("geometry").GetProperty("type").GetString());
        Assert.NotEqual(road, junction);
    }

    [Fact]
    public void Same_inputs_are_stable_and_different_codes_diverge()
    {
        var a = RoadGeometry.Build(ElementKind.LocalStreet, "LS-02", 24.73, 46.77, 0.42m, 9m, 0m, RoadClass.D);
        var again = RoadGeometry.Build(ElementKind.LocalStreet, "LS-02", 24.73, 46.77, 0.42m, 9m, 0m, RoadClass.D);
        var other = RoadGeometry.Build(ElementKind.LocalStreet, "LS-08", 24.73, 46.77, 0.42m, 9m, 0m, RoadClass.D);
        Assert.Equal(a, again);
        Assert.NotEqual(a, other);
    }

    [Fact]
    public void Municipality_boundary_is_a_closed_hexagon_around_its_center()
    {
        const double lat = 24.64, lng = 46.71;
        var ring = Ring(AdminBoundaries.Municipality(lat, lng, "البطحاء"));
        Assert.Equal(7, ring.Count);
        Assert.Equal(ring[0], ring[^1]);
        foreach (var point in ring.Take(6))
            Assert.InRange(Meters(lat, lng, point.Lat, point.Lng), 1450, 1650);
    }

    [Fact]
    public void Sector_boundary_encloses_its_municipality_centers()
    {
        (double Lat, double Lng)[] centers = { (24.73, 46.77), (24.67, 46.86), (24.75, 46.82) };
        var ring = Ring(AdminBoundaries.Sector(centers, "قطاع الشرق"));
        Assert.Equal(ring[0], ring[^1]);
        foreach (var center in centers)
            Assert.True(Contains(ring, center.Lat, center.Lng), $"{center} fell outside the sector boundary");
    }

    [Fact]
    public void Backfill_fills_blank_geojson_and_keeps_existing_geometry()
    {
        var path = Path.Combine(Path.GetTempPath(), "rpms-geo-" + Guid.NewGuid().ToString("N") + ".db");
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=" + path).Options;
        try
        {
            int blankId, keptId;
            const string custom = "{\"type\":\"Feature\",\"properties\":{\"kind\":\"Section\"},\"geometry\":{\"type\":\"LineString\",\"coordinates\":[[46.70,24.70],[46.71,24.71]]}}";
            using (var db = new AppDbContext(options))
            {
                db.Database.EnsureCreated();
                var sector = new Sector { Name = "قطاع الوسط" };
                db.Sectors.Add(sector);
                db.SaveChanges();
                var muni = new Municipality { Name = "البطحاء", SectorId = sector.Id, CenterLat = 24.64, CenterLng = 46.71 };
                db.Municipalities.Add(muni);
                db.SaveChanges();
                var blank = Element(muni, "R-BLANK", "");
                var kept = Element(muni, "R-KEPT", custom);
                db.Elements.AddRange(blank, kept);
                db.SaveChanges();
                blankId = blank.Id;
                keptId = kept.Id;
            }

            using (var db = new AppDbContext(options))
            {
                GeometrySchema.EnsureColumn(db);
                GeometrySchema.EnsureColumn(db);
                Assert.Equal(1, GeometrySchema.Backfill(db));
                Assert.Equal(0, GeometrySchema.Backfill(db));
                var filled = db.Elements.Single(e => e.Id == blankId);
                var kept = db.Elements.Single(e => e.Id == keptId);
                Assert.Equal(custom, kept.GeoJson);
                using var doc = JsonDocument.Parse(filled.GeoJson);
                Assert.Equal("LineString", doc.RootElement.GetProperty("geometry").GetProperty("type").GetString());
            }
        }
        finally
        {
            TryDelete(path);
        }
    }

    [Fact]
    public void Existing_sqlite_database_gains_a_geojson_column_and_backfilled_shapes()
    {
        var path = Path.Combine(Path.GetTempPath(), "rpms-upgrade-" + Guid.NewGuid().ToString("N") + ".db");
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=" + path).Options;
        try
        {
            int id;
            using (var db = new AppDbContext(options))
            {
                db.Database.EnsureCreated();
                var sector = new Sector { Name = "قطاع الشمال" };
                db.Sectors.Add(sector);
                db.SaveChanges();
                var muni = new Municipality { Name = "الشمال", SectorId = sector.Id, CenterLat = 24.82, CenterLng = 46.70 };
                db.Municipalities.Add(muni);
                db.SaveChanges();
                var element = Element(muni, "R-OLD", "{\"type\":\"Feature\"}");
                element.Kind = ElementKind.Region;
                element.LengthKm = 5.2m;
                element.WidthM = 8m;
                element.AreaM2 = 41000m;
                db.Elements.Add(element);
                db.SaveChanges();
                id = element.Id;
                db.Database.ExecuteSqlRaw("ALTER TABLE \"Elements\" DROP COLUMN \"GeoJson\"");
            }

            using (var db = new AppDbContext(options))
            {
                Assert.False(ColumnExists(db));
                GeometrySchema.EnsureColumn(db);
                Assert.True(ColumnExists(db));
                Assert.Equal(1, GeometrySchema.Backfill(db));
                var element = db.Elements.Single(e => e.Id == id);
                using var doc = JsonDocument.Parse(element.GeoJson);
                Assert.Equal("Polygon", doc.RootElement.GetProperty("geometry").GetProperty("type").GetString());
                Assert.Equal("Region", doc.RootElement.GetProperty("properties").GetProperty("kind").GetString());
            }
        }
        finally
        {
            TryDelete(path);
        }
    }

    [Fact]
    public void Sql_server_script_stores_geojson_as_unbounded_nvarchar_without_an_index()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=localhost;Database=RpmsSchemaCheck;Trusted_Connection=True;TrustServerCertificate=True")
            .Options;
        using var db = new AppDbContext(options);
        var script = db.Database.GenerateCreateScript();
        Assert.Contains("[GeoJson] nvarchar(max) NOT NULL", script, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("INDEX", script.Split('\n').First(line => line.Contains("GeoJson", StringComparison.OrdinalIgnoreCase)), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("nvarchar(max)", GeometrySchema.SqlServerAddColumn, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("TEXT", GeometrySchema.SqliteAddColumn, StringComparison.Ordinal);
    }

    static NetworkElement Element(Municipality muni, string code, string geoJson) => new()
    {
        Code = code,
        Name = "طريق الاختبار",
        Kind = ElementKind.Section,
        Class = RoadClass.B,
        Surface = SurfaceKind.Asphalt,
        Status = OpStatus.Active,
        MunicipalityId = muni.Id,
        SectorId = muni.SectorId,
        FromPoint = "بداية",
        ToPoint = "نهاية",
        LengthKm = 2.4m,
        WidthM = 16m,
        AreaM2 = 38400m,
        LaneCount = 3,
        Lat = 24.65,
        Lng = 46.72,
        Band = CondBand.Good,
        Source = CondSource.Gis,
        GeoJson = geoJson
    };

    static bool ColumnExists(AppDbContext db)
    {
        var connection = db.Database.GetDbConnection();
        var opened = connection.State != System.Data.ConnectionState.Open;
        if (opened) connection.Open();
        try { return GeometrySchema.ColumnExists(connection, sqlServer: false); }
        finally { if (opened) connection.Close(); }
    }

    static List<(double Lng, double Lat)> Line(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.GetProperty("geometry").GetProperty("coordinates").EnumerateArray()
            .Select(pair => (pair[0].GetDouble(), pair[1].GetDouble()))
            .ToList();
    }

    static List<(double Lng, double Lat)> Ring(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.GetProperty("geometry").GetProperty("coordinates")[0].EnumerateArray()
            .Select(pair => (pair[0].GetDouble(), pair[1].GetDouble()))
            .ToList();
    }

    static double AreaM2(IReadOnlyList<(double Lng, double Lat)> ring)
    {
        double lat0 = ring.Average(p => p.Lat);
        double lng0 = ring.Average(p => p.Lng);
        double mLat = 111_320, mLng = 111_320 * Math.Cos(lat0 * Math.PI / 180);
        double sum = 0;
        for (int i = 0; i < ring.Count - 1; i++)
        {
            double ax = (ring[i].Lng - lng0) * mLng, ay = (ring[i].Lat - lat0) * mLat;
            double bx = (ring[i + 1].Lng - lng0) * mLng, by = (ring[i + 1].Lat - lat0) * mLat;
            sum += ax * by - bx * ay;
        }
        return Math.Abs(sum) / 2;
    }

    static bool Contains(IReadOnlyList<(double Lng, double Lat)> ring, double lat, double lng)
    {
        bool inside = false;
        for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
        {
            var a = ring[i];
            var b = ring[j];
            if (((a.Lat > lat) != (b.Lat > lat)) &&
                (lng < (b.Lng - a.Lng) * (lat - a.Lat) / (b.Lat - a.Lat) + a.Lng))
                inside = !inside;
        }
        return inside;
    }

    static double Meters(double lat1, double lng1, double lat2, double lng2)
    {
        const double radius = 6371000;
        double dLat = (lat2 - lat1) * Math.PI / 180;
        double dLng = (lng2 - lng1) * Math.PI / 180;
        double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                   Math.Cos(lat1 * Math.PI / 180) * Math.Cos(lat2 * Math.PI / 180) *
                   Math.Sin(dLng / 2) * Math.Sin(dLng / 2);
        return 2 * radius * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }

    static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { /* the assertion already ran */ }
    }
}
