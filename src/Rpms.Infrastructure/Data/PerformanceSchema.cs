using System.Data;
using Microsoft.EntityFrameworkCore;

namespace Rpms.Infrastructure.Data;

/// <summary>
/// EnsureCreated builds indexes for a new database and then never alters one that already has tables.
/// Azure SQL (rpmsdb) and existing SQLite files therefore need these statements at startup.
/// Each statement is idempotent. GeoJson is never part of a key or an INCLUDE list.
/// </summary>
public static class PerformanceSchema
{
    public const string MapIndex = "IX_Elements_MunicipalityId_Lat_Lng";

    public static readonly string[] MapIncludeColumns =
    [
        "Code", "Name", "Kind", "Class", "Band", "Udi", "AreaM2", "Status"
    ];

    public static readonly IndexSpec[] Indexes =
    [
        new("IX_Elements_MunicipalityId_Kind_Status", "Elements", "MunicipalityId", "Kind", "Status"),
        new("IX_Elements_SectorId_Status", "Elements", "SectorId", "Status"),
        new("IX_Elements_Status_Band_Udi", "Elements", "Status", "Band", "Udi"),
        new("IX_Elements_MunicipalityId_Lat_Lng", "Elements", MapIncludeColumns, "MunicipalityId", "Lat", "Lng"),
        new("IX_WorkOrders_ElementId_Status_CompletedAt", "WorkOrders", "ElementId", "Status", "CompletedAt"),
        new("IX_WorkOrders_Status_DueAt", "WorkOrders", "Status", "DueAt"),
        new("IX_Complaints_ElementId_Status", "Complaints", "ElementId", "Status"),
        new("IX_Complaints_Status_CreatedAt", "Complaints", "Status", "CreatedAt"),
        new("IX_PlanItems_PlanId_Status_ElementId", "PlanItems", "PlanId", "Status", "ElementId"),
        new("IX_PlanItems_ElementId_Status", "PlanItems", "ElementId", "Status"),
        new("IX_Inspections_ElementId_InspectedAt", "Inspections", "ElementId", "InspectedAt")
    ];

    public static void EnsureIndexes(AppDbContext db)
    {
        ArgumentNullException.ThrowIfNull(db);
        var connection = db.Database.GetDbConnection();
        var openedHere = connection.State != ConnectionState.Open;
        if (openedHere) connection.Open();
        try
        {
            bool sqlServer = db.Database.IsSqlServer();
            foreach (var index in Indexes)
            {
                using var command = connection.CreateCommand();
                command.CommandText = sqlServer ? SqlServer(index) : Sqlite(index);
                command.ExecuteNonQuery();
            }
        }
        finally
        {
            if (openedHere) connection.Close();
        }
    }

    public static string SqlServer(IndexSpec index)
    {
        var keys = string.Join(", ", index.Columns.Select(column => "[" + column + "]"));
        var include = index.Include is { Length: > 0 }
            ? " INCLUDE (" + string.Join(", ", index.Include.Select(column => "[" + column + "]")) + ")"
            : "";
        return "IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'" + index.Name
            + "' AND object_id = OBJECT_ID(N'dbo." + index.Table + "')) CREATE INDEX ["
            + index.Name + "] ON [dbo].[" + index.Table + "] (" + keys + ")" + include + ";";
    }

    public static string Sqlite(IndexSpec index)
    {
        var keys = string.Join(", ", index.Columns.Select(column => "\"" + column + "\""));
        return "CREATE INDEX IF NOT EXISTS \"" + index.Name + "\" ON \"" + index.Table + "\" (" + keys + ");";
    }

    public sealed record IndexSpec(string Name, string Table, string[]? Include, params string[] Columns)
    {
        public IndexSpec(string name, string table, params string[] columns) : this(name, table, null, columns) { }
    }
}
