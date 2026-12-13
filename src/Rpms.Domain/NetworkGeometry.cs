using System.Text.Json;

namespace Rpms.Domain;

/// <summary>
/// Deterministic map geometry for network elements and administrative areas.
/// Coordinates are WGS84. The browser fallback in wwwroot/js/site.js mirrors the element layout.
/// </summary>
public static class RoadGeometry
{
    public static string For(NetworkElement element) =>
        Build(element.Kind, element.Code, element.Lat, element.Lng, element.LengthKm, element.WidthM, element.AreaM2, element.Class);

    public static string Build(ElementKind kind, string code, double lat, double lng, decimal lengthKm, decimal widthM, decimal areaM2, RoadClass roadClass = RoadClass.C)
    {
        var rng = new GeoRng(code);
        return kind switch
        {
            ElementKind.Region => Polygon(ZoneFootprintM2(lengthKm, widthM, areaM2), lat, lng, rng, sides: 8, jitter: 0.34, "Region", widthM, lengthKm, areaM2),
            ElementKind.Intersection => Polygon(Math.Max((double)areaM2, 900), lat, lng, rng, sides: 8, jitter: 0.08, "Intersection", widthM, lengthKm, areaM2),
            _ => Line(kind, lat, lng, lengthKm, widthM, areaM2, roadClass, rng)
        };
    }

    /// <summary>
    /// AreaM2 on a zone is paved street area, not the district footprint.
    /// Expand by a typical block spacing so the polygon is the land the streets serve.
    /// </summary>
    public static double ZoneFootprintM2(decimal lengthKm, decimal widthM, decimal areaM2)
    {
        double width = widthM > 0 ? (double)widthM : 8;
        double pavement = areaM2 > 0 ? (double)areaM2 : (double)lengthKm * 1000 * width;
        if (pavement <= 0) pavement = 20_000;
        double land = pavement * (160d / width);
        return Math.Clamp(land, 450_000, 2_400_000);
    }

    static string Line(ElementKind kind, double lat, double lng, decimal lengthKm, decimal widthM, decimal areaM2, RoadClass roadClass, GeoRng rng)
    {
        double lengthM = (double)lengthKm * 1000;
        if (lengthM < 40) lengthM = kind == ElementKind.LocalStreet ? 160 : 450;
        int vertices = lengthM switch
        {
            >= 3200 => 8,
            >= 1800 => 6,
            >= 700 => 5,
            _ => 4
        };
        double step = lengthM / (vertices - 1);
        double[] axes = { 0, Math.PI / 2, Math.PI / 4, 3 * Math.PI / 4 };
        double heading = axes[(int)(rng.Next() * axes.Length) % axes.Length];
        heading += (rng.Next() - 0.5) * 0.2;
        double wobble = kind == ElementKind.LocalStreet ? 0.72 : roadClass is RoadClass.A or RoadClass.B ? 0.26 : 0.42;

        var raw = new List<(double East, double North)>(vertices);
        double east = 0, north = 0;
        for (int i = 0; i < vertices; i++)
        {
            raw.Add((east, north));
            if (i == vertices - 1) break;
            heading += (rng.Next() - 0.5) * wobble;
            east += Math.Sin(heading) * step;
            north += Math.Cos(heading) * step;
        }

        double midEast = raw.Average(p => p.East);
        double midNorth = raw.Average(p => p.North);
        var line = raw.Select(p => GeoMath.Offset(lat, lng, p.North - midNorth, p.East - midEast)).ToList();
        return Feature("LineString", GeoMath.Positions(line, close: false), Props(kind.ToString(), widthM, lengthKm, areaM2));
    }

    static string Polygon(double areaM2, double lat, double lng, GeoRng rng, int sides, double jitter, string kind, decimal widthM, decimal lengthKm, decimal storedArea)
    {
        double rotation = rng.Next() * Math.PI;
        double baseR = Math.Sqrt(Math.Max(areaM2, 100) / Math.PI);
        var raw = new List<(double East, double North)>(sides);
        for (int i = 0; i < sides; i++)
        {
            double angle = rotation + i * 2 * Math.PI / sides;
            double radius = baseR * (1 + (rng.Next() - 0.5) * jitter);
            raw.Add((Math.Sin(angle) * radius, Math.Cos(angle) * radius));
        }

        double current = Math.Abs(GeoMath.Shoelace(raw));
        double scale = current > 1 ? Math.Sqrt(areaM2 / current) : 1;
        var ring = raw.Select(p => GeoMath.Offset(lat, lng, p.North * scale, p.East * scale)).ToList();
        return Feature("Polygon", new[] { GeoMath.Positions(ring, close: true) }, Props(kind, widthM, lengthKm, storedArea));
    }

    static object Props(string kind, decimal widthM, decimal lengthKm, decimal areaM2) => new
    {
        kind,
        widthM = Math.Round((double)widthM, 2),
        lengthKm = Math.Round((double)lengthKm, 3),
        areaM2 = Math.Round((double)areaM2, 1)
    };

    internal static string Feature(string geometryType, object coordinates, object properties) =>
        JsonSerializer.Serialize(new
        {
            type = "Feature",
            properties,
            geometry = new { type = geometryType, coordinates }
        });
}

public static class AdminBoundaries
{
    public const double MunicipalityRadiusM = 1550;
    public const double SectorRingM = 1750;

    public static string Municipality(double lat, double lng, string name) =>
        RegularPolygon(lat, lng, MunicipalityRadiusM, 6, GeoMath.Hash(name) / 4294967295d * 0.4, "Municipality", name);

    public static string Sector(IReadOnlyList<(double Lat, double Lng)> centers, string name)
    {
        if (centers.Count == 0) return "";
        if (centers.Count == 1)
            return RegularPolygon(centers[0].Lat, centers[0].Lng, 2500, 6, 0.15, "Sector", name);

        var samples = new List<(double Lat, double Lng)>();
        foreach (var center in centers)
        {
            for (int i = 0; i < 12; i++)
            {
                double angle = i * Math.PI * 2 / 12;
                samples.Add(GeoMath.Offset(center.Lat, center.Lng, Math.Cos(angle) * SectorRingM, Math.Sin(angle) * SectorRingM));
            }
        }

        var hull = GeoMath.ConvexHull(samples);
        if (hull.Count < 3)
            return RegularPolygon(centers[0].Lat, centers[0].Lng, 2500, 6, 0.15, "Sector", name);
        return RoadGeometry.Feature("Polygon", new[] { GeoMath.Positions(hull, close: true) }, new { kind = "Sector", name });
    }

    static string RegularPolygon(double lat, double lng, double radiusM, int sides, double rotation, string kind, string name)
    {
        var ring = new List<(double Lat, double Lng)>(sides);
        for (int i = 0; i < sides; i++)
        {
            double angle = rotation + i * 2 * Math.PI / sides;
            ring.Add(GeoMath.Offset(lat, lng, Math.Cos(angle) * radiusM, Math.Sin(angle) * radiusM));
        }
        return RoadGeometry.Feature("Polygon", new[] { GeoMath.Positions(ring, close: true) }, new { kind, name });
    }
}

static class GeoMath
{
    public const double MetersPerDegreeLat = 111_320d;

    public static double MetersPerDegreeLng(double lat) =>
        MetersPerDegreeLat * Math.Cos(lat * Math.PI / 180d);

    public static uint Hash(string text)
    {
        uint h = 2166136261;
        foreach (char unit in text ?? "")
        {
            h ^= unit;
            h *= 16777619;
        }
        return h;
    }

    public static (double Lat, double Lng) Offset(double lat, double lng, double northM, double eastM) =>
        (lat + northM / MetersPerDegreeLat, lng + eastM / MetersPerDegreeLng(lat));

    public static double[][] Positions(IReadOnlyList<(double Lat, double Lng)> points, bool close)
    {
        var list = new List<double[]>(points.Count + 1);
        foreach (var point in points)
            list.Add(new[] { Math.Round(point.Lng, 6), Math.Round(point.Lat, 6) });
        if (close && list.Count > 0)
        {
            var first = list[0];
            var last = list[^1];
            if (first[0] != last[0] || first[1] != last[1])
                list.Add(new[] { first[0], first[1] });
        }
        return list.ToArray();
    }

    public static double Shoelace(IReadOnlyList<(double East, double North)> points)
    {
        double sum = 0;
        for (int i = 0; i < points.Count; i++)
        {
            var a = points[i];
            var b = points[(i + 1) % points.Count];
            sum += a.East * b.North - b.East * a.North;
        }
        return sum / 2;
    }

    public static List<(double Lat, double Lng)> ConvexHull(IReadOnlyList<(double Lat, double Lng)> points)
    {
        var ordered = points
            .Distinct()
            .OrderBy(p => p.Lng)
            .ThenBy(p => p.Lat)
            .ToList();
        if (ordered.Count <= 2) return ordered;

        static double Cross((double Lat, double Lng) o, (double Lat, double Lng) a, (double Lat, double Lng) b) =>
            (a.Lng - o.Lng) * (b.Lat - o.Lat) - (a.Lat - o.Lat) * (b.Lng - o.Lng);

        var lower = new List<(double Lat, double Lng)>();
        foreach (var point in ordered)
        {
            while (lower.Count >= 2 && Cross(lower[^2], lower[^1], point) <= 0)
                lower.RemoveAt(lower.Count - 1);
            lower.Add(point);
        }

        var upper = new List<(double Lat, double Lng)>();
        for (int i = ordered.Count - 1; i >= 0; i--)
        {
            var point = ordered[i];
            while (upper.Count >= 2 && Cross(upper[^2], upper[^1], point) <= 0)
                upper.RemoveAt(upper.Count - 1);
            upper.Add(point);
        }

        lower.RemoveAt(lower.Count - 1);
        upper.RemoveAt(upper.Count - 1);
        lower.AddRange(upper);
        return lower;
    }
}

sealed class GeoRng
{
    uint _state;
    public GeoRng(string key) => _state = GeoMath.Hash(key ?? "");

    public double Next()
    {
        _state = unchecked(_state * 1664525u + 1013904223u);
        return (_state >> 8) / 16777216d;
    }
}
