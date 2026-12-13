using Microsoft.EntityFrameworkCore;
using Rpms.Domain;

namespace Rpms.Infrastructure.Data;

/// <summary>
/// EnsureCreated builds a missing database but does not alter one that already has tables.
/// Azure SQL (rpmsdb) and existing SQLite files therefore need an explicit column add and a
/// geometry backfill. Fresh databases already include GeoJson from the current model.
/// </summary>
public static class GeometrySchema
{
    public const string SqlServerAddColumn =
        "ALTER TABLE [Elements] ADD [GeoJson] nvarchar(max) NOT NULL CONSTRAINT [DF_Elements_GeoJson] DEFAULT (N'');";

    public const string SqliteAddColumn =
        "ALTER TABLE \"Elements\" ADD COLUMN \"GeoJson\" TEXT NOT NULL DEFAULT '';";

    public static void EnsureColumn(AppDbContext db)
    {
        var connection = db.Database.GetDbConnection();
        var openedHere = connection.State != System.Data.ConnectionState.Open;
        if (openedHere) connection.Open();
        try
        {
            bool sqlServer = db.Database.IsSqlServer();
            if (ColumnExists(connection, sqlServer)) return;
            using var command = connection.CreateCommand();
            command.CommandText = sqlServer ? SqlServerAddColumn : SqliteAddColumn;
            command.ExecuteNonQuery();
        }
        finally
        {
            if (openedHere) connection.Close();
        }
    }

    public static int Backfill(AppDbContext db)
    {
        var pending = db.Elements.Where(e => string.IsNullOrEmpty(e.GeoJson)).ToList();
        if (pending.Count == 0) return 0;
        foreach (var element in pending)
            element.GeoJson = RoadGeometry.For(element);
        db.SaveChanges();
        return pending.Count;
    }

    public static bool ColumnExists(System.Data.Common.DbConnection connection, bool sqlServer)
    {
        using var command = connection.CreateCommand();
        if (sqlServer)
        {
            command.CommandText = "SELECT COL_LENGTH(N'dbo.Elements', N'GeoJson')";
            var length = command.ExecuteScalar();
            return length is not null and not DBNull;
        }

        command.CommandText = "SELECT COUNT(*) FROM pragma_table_info('Elements') WHERE name = 'GeoJson' COLLATE NOCASE";
        return Convert.ToInt32(command.ExecuteScalar()) > 0;
    }
}
