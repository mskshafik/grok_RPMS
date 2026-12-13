using System.Reflection;
using System.Text.Json;

namespace Rpms.Infrastructure.Import;

/// <summary>
/// WGS84 shapes dissolved from the Droob file geodatabase (local-street centerlines).
/// NetworkElement.Code is the join key: region codes and matched street codes.
/// </summary>
public static class DroobBoundaries
{
    public const string SourceCrs = "EPSG:32638";
    public const string TargetCrs = "EPSG:4326";
    public const string LayerName = "Export_Output";

    static readonly Lazy<BoundaryPack> Pack = new(Load);

    public static string? MunicipalityFeature(string name) =>
        FeatureFor(Pack.Value.Municipalities.Values.FirstOrDefault(m => m.Name == name)?.Ring, "Municipality");

    public static string? SectorFeature(string name) =>
        Pack.Value.Sectors.TryGetValue(name, out var shape) ? FeatureFor(shape.Ring, "Sector") : null;

    internal static BoundaryPack Current => Pack.Value;

    internal static string Polygon(string kind, decimal widthM, decimal lengthKm, decimal areaM2, IReadOnlyList<double[]> ring) =>
        JsonSerializer.Serialize(new
        {
            type = "Feature",
            properties = new
            {
                kind,
                widthM = (double)widthM,
                lengthKm = (double)lengthKm,
                areaM2 = (double)areaM2
            },
            geometry = new { type = "Polygon", coordinates = new[] { ring } }
        });

    internal static string Line(string kind, decimal widthM, decimal lengthKm, decimal areaM2, IReadOnlyList<double[]> line) =>
        JsonSerializer.Serialize(new
        {
            type = "Feature",
            properties = new
            {
                kind,
                widthM = (double)widthM,
                lengthKm = (double)lengthKm,
                areaM2 = (double)areaM2
            },
            geometry = new { type = "LineString", coordinates = line }
        });

    static string? FeatureFor(IReadOnlyList<double[]>? ring, string kind) =>
        ring is { Count: >= 4 } ? Polygon(kind, 0, 0, 0, ring) : null;

    static BoundaryPack Load()
    {
        using var stream = DroobCatalog.Open("boundaries.json");
        var pack = JsonSerializer.Deserialize<BoundaryPack>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidOperationException("boundaries.json is empty.");
        if (!string.Equals(pack.SourceCrs, SourceCrs, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(pack.TargetCrs, TargetCrs, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Boundary pack CRS is not UTM 38N reprojected to WGS84.");
        return pack;
    }
}

internal sealed class BoundaryPack
{
    public string SourceCrs { get; set; } = "";
    public string TargetCrs { get; set; } = "";
    public string Layer { get; set; } = "";
    public int Features { get; set; }
    public Dictionary<string, AreaShape> Regions { get; set; } = new();
    public Dictionary<string, LineShape> Streets { get; set; } = new();
    public Dictionary<string, MuniShape> Municipalities { get; set; } = new();
    public Dictionary<string, DistrictShape> Districts { get; set; } = new();
    public Dictionary<string, AreaShape> Sectors { get; set; } = new();
}

internal class AreaShape
{
    public double Lat { get; set; }
    public double Lng { get; set; }
    public List<double[]> Ring { get; set; } = new();
}

internal sealed class LineShape
{
    public double Lat { get; set; }
    public double Lng { get; set; }
    public List<double[]> Line { get; set; } = new();
}

internal sealed class MuniShape : AreaShape
{
    public string Name { get; set; } = "";
}

internal sealed class DistrictShape
{
    public string Name { get; set; } = "";
    public string Munic { get; set; } = "";
}
