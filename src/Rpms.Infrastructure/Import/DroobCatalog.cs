using System.Reflection;
using System.Text;

namespace Rpms.Infrastructure.Import;

internal static class DroobCatalog
{
    public static List<ElementRow> Elements() => Read("network_elements.csv", static row => new ElementRow
    {
        ElementId = Cell(row, "ElementId"),
        Code = Cell(row, "Code"),
        Name = Cell(row, "Name"),
        ElementType = Cell(row, "ElementType"),
        ParentId = Cell(row, "ParentId"),
        MunicNo = Cell(row, "MunicNo"),
        DistrictNo = Cell(row, "DistrictNo"),
        RoadClass = Cell(row, "RoadClass"),
        SurfaceType = Cell(row, "SurfaceType"),
        Status = Cell(row, "Status"),
        Condition = Cell(row, "Condition"),
        UdiValue = Cell(row, "UdiValue"),
        UdiDate = Cell(row, "UdiDate"),
        LengthKm = Cell(row, "LengthKm"),
        WidthM = Cell(row, "WidthM"),
        AreaM2 = Cell(row, "AreaM2"),
        Lat = Cell(row, "Lat"),
        Lon = Cell(row, "Lon")
    });

    public static List<ContractRow> Contracts() => Read("contracts.csv", static row => new ContractRow
    {
        ContractCode = Cell(row, "ContractCode"),
        ContractNo = Cell(row, "ContractNo"),
        Name = Cell(row, "Name"),
        ContractType = Cell(row, "ContractType"),
        Munic = Cell(row, "Munic"),
        StartDate = Cell(row, "StartDate"),
        EndDate = Cell(row, "EndDate"),
        Active = Cell(row, "Active"),
        ContractorCode = Cell(row, "ContractorCode"),
        ContractorName = Cell(row, "ContractorName")
    });

    public static List<PlanRow> Plans() => Read("maintenance_plans.csv", static row => new PlanRow
    {
        PlanYear = Cell(row, "PlanYear"),
        ElementCode = Cell(row, "ElementCode"),
        WorkType = Cell(row, "WorkType"),
        AreaM2 = Cell(row, "AreaM2"),
        UnitCost = Cell(row, "UnitCost"),
        EstCost = Cell(row, "EstCost"),
        Priority = Cell(row, "Priority"),
        UdiAtPlan = Cell(row, "UdiAtPlan"),
        Status = Cell(row, "Status")
    });

    public static Stream Open(string fileName)
    {
        var assembly = typeof(DroobCatalog).Assembly;
        var name = assembly.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith(fileName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("Catalog file is not embedded: " + fileName);
        return assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException(name);
    }

    static List<T> Read<T>(string fileName, Func<Dictionary<string, string>, T> map)
    {
        using var stream = Open(fileName);
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var header = reader.ReadLine();
        if (header is null) return new List<T>();
        var columns = Split(header);
        var rows = new List<T>();
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (line.Length == 0) continue;
            var cells = Split(line);
            var record = new Dictionary<string, string>(columns.Length, StringComparer.Ordinal);
            for (int i = 0; i < columns.Length; i++)
                record[columns[i]] = i < cells.Length ? cells[i].Trim() : "";
            rows.Add(map(record));
        }
        return rows;
    }

    static string Cell(Dictionary<string, string> row, string name) =>
        row.TryGetValue(name, out var value) ? value : "";

    static string[] Split(string line)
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
            else if (ch == ',') { cells.Add(current.ToString()); current.Clear(); }
            else current.Append(ch);
        }
        cells.Add(current.ToString());
        return cells.ToArray();
    }
}

internal sealed class ElementRow
{
    public string ElementId { get; init; } = "";
    public string Code { get; init; } = "";
    public string Name { get; init; } = "";
    public string ElementType { get; init; } = "";
    public string ParentId { get; init; } = "";
    public string MunicNo { get; init; } = "";
    public string DistrictNo { get; init; } = "";
    public string RoadClass { get; init; } = "";
    public string SurfaceType { get; init; } = "";
    public string Status { get; init; } = "";
    public string Condition { get; init; } = "";
    public string UdiValue { get; init; } = "";
    public string UdiDate { get; init; } = "";
    public string LengthKm { get; init; } = "";
    public string WidthM { get; init; } = "";
    public string AreaM2 { get; init; } = "";
    public string Lat { get; init; } = "";
    public string Lon { get; init; } = "";

    public bool IsPlaceholder =>
        string.IsNullOrWhiteSpace(MunicNo)
        || Code.StartsWith("DEMO", StringComparison.OrdinalIgnoreCase)
        || ElementId.StartsWith("demo", StringComparison.OrdinalIgnoreCase)
        || ElementId.StartsWith("road_", StringComparison.OrdinalIgnoreCase)
        || Name.Contains("تجريبي", StringComparison.Ordinal);
}

internal sealed class ContractRow
{
    public string ContractCode { get; init; } = "";
    public string ContractNo { get; init; } = "";
    public string Name { get; init; } = "";
    public string ContractType { get; init; } = "";
    public string Munic { get; init; } = "";
    public string StartDate { get; init; } = "";
    public string EndDate { get; init; } = "";
    public string Active { get; init; } = "";
    public string ContractorCode { get; init; } = "";
    public string ContractorName { get; init; } = "";
}

internal sealed class PlanRow
{
    public string PlanYear { get; init; } = "";
    public string ElementCode { get; init; } = "";
    public string WorkType { get; init; } = "";
    public string AreaM2 { get; init; } = "";
    public string UnitCost { get; init; } = "";
    public string EstCost { get; init; } = "";
    public string Priority { get; init; } = "";
    public string UdiAtPlan { get; init; } = "";
    public string Status { get; init; } = "";
}
