using System.Text.Encodings.Web;
using System.Text.Json;
using Rpms.Infrastructure.Import;

namespace Rpms.Web.Services;

public static class MapShapes
{
    public static readonly JsonSerializerOptions Json = new()
    {
        Encoder = JavaScriptEncoder.Default,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static object Element(NetworkElement element) => new
    {
        id = element.Id,
        code = element.Code,
        name = element.Name,
        kind = Labels.Kind(element.Kind),
        kindKey = element.Kind.ToString(),
        band = Labels.Band(element.Band),
        bandKey = element.Band.ToString(),
        cls = element.Class.ToString(),
        lat = element.Lat,
        lng = element.Lng,
        lengthKm = element.LengthKm,
        widthM = element.WidthM,
        areaM2 = element.AreaM2,
        geojson = element.GeoJson ?? "",
        muni = element.Municipality?.Name,
        sector = element.Sector?.Name,
        pci = element.Pci,
        udi = element.Udi
    };

    public static string One(NetworkElement element) =>
        JsonSerializer.Serialize(new[] { Element(element) }, Json);

    public static string Collection(IReadOnlyList<NetworkElement> elements, IReadOnlyList<Municipality> municipalities)
    {
        var payload = new
        {
            elements = elements.Select(Element).ToList(),
            municipalities = municipalities.Select(muni => new
            {
                id = muni.Id,
                name = muni.Name,
                sector = muni.Sector?.Name,
                geojson = DroobBoundaries.MunicipalityFeature(muni.Name)
                    ?? AdminBoundaries.Municipality(muni.CenterLat, muni.CenterLng, muni.Name)
            }).ToList(),
            sectors = municipalities
                .GroupBy(muni => muni.SectorId)
                .Select(group => new
                {
                    id = group.Key,
                    name = group.First().Sector?.Name ?? "",
                    geojson = DroobBoundaries.SectorFeature(group.First().Sector?.Name ?? "")
                        ?? AdminBoundaries.Sector(
                            group.Select(muni => (muni.CenterLat, muni.CenterLng)).ToList(),
                            group.First().Sector?.Name ?? "")
                }).ToList()
        };
        return JsonSerializer.Serialize(payload, Json);
    }
}
