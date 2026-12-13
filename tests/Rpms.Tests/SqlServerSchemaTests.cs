using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Rpms.Infrastructure.Data;
using Xunit;

namespace Rpms.Tests;

public class SqlServerSchemaTests
{
    [Fact]
    public void Create_script_has_a_single_cascade_path_between_any_tables()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=localhost;Database=RpmsSchemaCheck;Trusted_Connection=True;TrustServerCertificate=True")
            .Options;
        using var db = new AppDbContext(options);
        var script = db.Database.GenerateCreateScript();
        Assert.Contains("CREATE TABLE", script, StringComparison.OrdinalIgnoreCase);

        var graph = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var tables = new Regex(@"CREATE TABLE \[([^\]]+)\] \((.*?)\)\s*;", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        var fk = new Regex(
            @"FOREIGN KEY \([^)]+\) REFERENCES \[([^\]]+)\] \(\[[^\]]+\]\)(?: ON DELETE (CASCADE|SET NULL|NO ACTION))?",
            RegexOptions.IgnoreCase);
        var tableMatches = tables.Matches(script);
        Assert.NotEmpty(tableMatches);
        var fkCount = 0;
        foreach (Match table in tableMatches)
        {
            var dependent = table.Groups[1].Value;
            foreach (Match match in fk.Matches(table.Groups[2].Value))
            {
                fkCount++;
                if (!string.Equals(match.Groups[2].Value, "CASCADE", StringComparison.OrdinalIgnoreCase))
                    continue;
                var principal = match.Groups[1].Value;
                if (!graph.TryGetValue(principal, out var children))
                    graph[principal] = children = new List<string>();
                children.Add(dependent);
            }
        }

        Assert.Contains("[GeoJson] nvarchar(max)", script, StringComparison.OrdinalIgnoreCase);
        Assert.True(fkCount > 0, "SQL Server script did not contain foreign keys.");

        var problems = new List<string>();
        foreach (var start in graph.Keys)
        {
            var counts = PathCounts(start, graph);
            foreach (var pair in counts.Where(p => p.Value > 1))
                problems.Add($"{start} -> {pair.Key} ({pair.Value} cascade paths)");
        }

        Assert.True(problems.Count == 0, "SQL Server rejects multiple cascade paths: " + string.Join("; ", problems));
    }

    [Fact]
    public void Indexed_strings_fit_sql_server_index_keys()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=localhost;Database=RpmsSchemaCheck;Trusted_Connection=True;TrustServerCertificate=True")
            .Options;
        using var db = new AppDbContext(options);
        foreach (var entity in db.Model.GetEntityTypes())
        {
            var keyed = entity.GetIndexes().SelectMany(index => index.Properties)
                .Concat(entity.GetKeys().SelectMany(key => key.Properties))
                .Where(property => property.ClrType == typeof(string))
                .Distinct();
            foreach (var property in keyed)
            {
                var columnType = property.GetColumnType();
                Assert.True(
                    columnType is not null
                    && columnType.Contains("nvarchar(", StringComparison.OrdinalIgnoreCase)
                    && !columnType.Contains("max", StringComparison.OrdinalIgnoreCase),
                    $"{entity.Name}.{property.Name} column type '{columnType ?? "unbounded"}' cannot be a SQL Server index or key.");
            }
        }
    }

    [Fact]
    public void Performance_indexes_are_in_the_sql_server_script_and_do_not_cover_geojson()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=localhost;Database=RpmsSchemaCheck;Trusted_Connection=True;TrustServerCertificate=True")
            .Options;
        using var db = new AppDbContext(options);
        var script = db.Database.GenerateCreateScript();
        foreach (var index in PerformanceSchema.Indexes)
        {
            Assert.Contains(index.Name, script, StringComparison.Ordinal);
            var statement = PerformanceSchema.SqlServer(index);
            Assert.Contains("IF NOT EXISTS (SELECT 1 FROM sys.indexes", statement, StringComparison.Ordinal);
            Assert.Contains("OBJECT_ID(N'dbo." + index.Table + "')", statement, StringComparison.Ordinal);
            Assert.DoesNotContain("GeoJson", statement, StringComparison.Ordinal);
            Assert.Contains("CREATE INDEX IF NOT EXISTS", PerformanceSchema.Sqlite(index), StringComparison.Ordinal);
        }

        var map = Regex.Match(script, @"CREATE INDEX \[IX_Elements_MunicipalityId_Lat_Lng\].*?;", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        Assert.True(map.Success, "SQL Server script is missing the municipality/lat/lng index.");
        Assert.Contains("INCLUDE", map.Value, StringComparison.OrdinalIgnoreCase);
        foreach (var column in PerformanceSchema.MapIncludeColumns)
            Assert.Contains("[" + column + "]", map.Value, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("GeoJson", map.Value, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("[MunicipalityId]", PerformanceSchema.SqlServer(PerformanceSchema.Indexes.Single(i => i.Name == PerformanceSchema.MapIndex)), StringComparison.Ordinal);
        Assert.Contains("INCLUDE ([Code], [Name], [Kind], [Class], [Band], [Udi], [AreaM2], [Status])",
            PerformanceSchema.SqlServer(PerformanceSchema.Indexes.Single(i => i.Name == PerformanceSchema.MapIndex)),
            StringComparison.Ordinal);
    }

    [Fact]
    public void EnsureIndexes_is_idempotent_and_restores_a_dropped_index_on_sqlite()
    {
        var path = Path.Combine(Path.GetTempPath(), "rpms-idx-" + Guid.NewGuid().ToString("N") + ".db");
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=" + path).Options;
        try
        {
            using var db = new AppDbContext(options);
            db.Database.EnsureCreated();
            PerformanceSchema.EnsureIndexes(db);
            PerformanceSchema.EnsureIndexes(db);
            db.Database.ExecuteSqlRaw("DROP INDEX IF EXISTS \"IX_Elements_MunicipalityId_Kind_Status\"");
            Assert.DoesNotContain("IX_Elements_MunicipalityId_Kind_Status", IndexNames(db));
            PerformanceSchema.EnsureIndexes(db);
            var names = IndexNames(db);
            foreach (var index in PerformanceSchema.Indexes)
                Assert.Contains(index.Name, names);
        }
        finally
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (IOException) { }
        }
    }

    static List<string> IndexNames(AppDbContext db)
    {
        var connection = db.Database.GetDbConnection();
        var openedHere = connection.State != System.Data.ConnectionState.Open;
        if (openedHere) connection.Open();
        try
        {
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'index'";
            using var reader = command.ExecuteReader();
            var names = new List<string>();
            while (reader.Read()) names.Add(reader.GetString(0));
            return names;
        }
        finally
        {
            if (openedHere) connection.Close();
        }
    }

    private static Dictionary<string, int> PathCounts(string start, Dictionary<string, List<string>> graph)
    {
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var stack = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { start };
        var steps = 0;
        void Walk(string node)
        {
            if (!graph.TryGetValue(node, out var children)) return;
            foreach (var child in children)
            {
                if (++steps > 10000)
                    throw new InvalidOperationException("Cascade graph is too large or cyclic near " + start);
                if (!stack.Add(child))
                    throw new InvalidOperationException($"Cascade cycle: {node} -> {child}");
                counts[child] = counts.GetValueOrDefault(child) + 1;
                Walk(child);
                stack.Remove(child);
            }
        }

        Walk(start);
        return counts;
    }
}
