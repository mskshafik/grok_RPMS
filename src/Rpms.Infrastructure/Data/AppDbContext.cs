using Microsoft.EntityFrameworkCore;
using Rpms.Domain;

namespace Rpms.Infrastructure.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<Sector> Sectors => Set<Sector>();
    public DbSet<Municipality> Municipalities => Set<Municipality>();
    public DbSet<District> Districts => Set<District>();
    public DbSet<FieldTeam> Teams => Set<FieldTeam>();
    public DbSet<NetworkElement> Elements => Set<NetworkElement>();
    public DbSet<Lane> Lanes => Set<Lane>();
    public DbSet<SampleUnit> Samples => Set<SampleUnit>();
    public DbSet<Inspection> Inspections => Set<Inspection>();
    public DbSet<Distress> Distresses => Set<Distress>();
    public DbSet<SurveyBatch> Batches => Set<SurveyBatch>();
    public DbSet<SurveyReading> Readings => Set<SurveyReading>();
    public DbSet<PcrSnapshot> PcrSnapshots => Set<PcrSnapshot>();
    public DbSet<Contract> Contracts => Set<Contract>();
    public DbSet<Assignment> Assignments => Set<Assignment>();
    public DbSet<UnitPrice> UnitPrices => Set<UnitPrice>();
    public DbSet<AnnualPlan> Plans => Set<AnnualPlan>();
    public DbSet<MunicipalityBudget> MunicipalityBudgets => Set<MunicipalityBudget>();
    public DbSet<PlanItem> PlanItems => Set<PlanItem>();
    public DbSet<PreventiveSchedule> Schedules => Set<PreventiveSchedule>();
    public DbSet<Complaint> Complaints => Set<Complaint>();
    public DbSet<WorkOrder> WorkOrders => Set<WorkOrder>();
    public DbSet<CostLine> CostLines => Set<CostLine>();
    public DbSet<RoadAsset> Assets => Set<RoadAsset>();
    public DbSet<AssetCheck> AssetChecks => Set<AssetCheck>();
    public DbSet<SettingEntry> Settings => Set<SettingEntry>();
    public DbSet<ActivityEntry> Activities => Set<ActivityEntry>();
    public DbSet<AiLog> AiLogs => Set<AiLog>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        foreach (var p in b.Model.GetEntityTypes().SelectMany(t => t.GetProperties()))
        {
            if (p.ClrType == typeof(decimal) || p.ClrType == typeof(decimal?))
            {
                p.SetPrecision(18);
                p.SetScale(2);
            }
        }

        // Indexed strings must be bounded. SQL Server refuses an index on nvarchar(max).
        b.Entity<AppUser>().Property(x => x.UserName).HasMaxLength(64);
        b.Entity<NetworkElement>().Property(x => x.Code).HasMaxLength(64);
        b.Entity<SettingEntry>().Property(x => x.Key).HasMaxLength(128);
        b.Entity<Complaint>().Property(x => x.Number).HasMaxLength(40);
        b.Entity<WorkOrder>().Property(x => x.Number).HasMaxLength(40);
        b.Entity<Contract>().Property(x => x.Number).HasMaxLength(64);
        // Lengths in the operational export use four decimal places (kilometres).
        b.Entity<NetworkElement>().Property(x => x.LengthKm).HasPrecision(18, 4);

        b.Entity<AppUser>().HasIndex(x => x.UserName).IsUnique();
        b.Entity<NetworkElement>().HasIndex(x => x.Code).IsUnique();
        b.Entity<NetworkElement>().HasIndex(x => x.MunicipalityId);
        b.Entity<NetworkElement>().HasIndex(x => x.Kind);
        // Hot filters: municipality lists, sector dashboards, condition bands, and map bounds.
        // Names match PerformanceSchema so startup can add them to a database EnsureCreated will not alter.
        // GeoJson stays off every key and every INCLUDE list.
        b.Entity<NetworkElement>().HasIndex(x => new { x.MunicipalityId, x.Kind, x.Status })
            .HasDatabaseName("IX_Elements_MunicipalityId_Kind_Status");
        b.Entity<NetworkElement>().HasIndex(x => new { x.SectorId, x.Status })
            .HasDatabaseName("IX_Elements_SectorId_Status");
        b.Entity<NetworkElement>().HasIndex(x => new { x.Status, x.Band, x.Udi })
            .HasDatabaseName("IX_Elements_Status_Band_Udi");
        b.Entity<NetworkElement>().HasIndex(x => new { x.MunicipalityId, x.Lat, x.Lng })
            .HasDatabaseName("IX_Elements_MunicipalityId_Lat_Lng")
            .IncludeProperties(x => new { x.Code, x.Name, x.Kind, x.Class, x.Band, x.Udi, x.AreaM2, x.Status });
        b.Entity<WorkOrder>().HasIndex(x => new { x.ElementId, x.Status, x.CompletedAt })
            .HasDatabaseName("IX_WorkOrders_ElementId_Status_CompletedAt");
        b.Entity<WorkOrder>().HasIndex(x => new { x.Status, x.DueAt })
            .HasDatabaseName("IX_WorkOrders_Status_DueAt");
        b.Entity<Complaint>().HasIndex(x => new { x.ElementId, x.Status })
            .HasDatabaseName("IX_Complaints_ElementId_Status");
        b.Entity<Complaint>().HasIndex(x => new { x.Status, x.CreatedAt })
            .HasDatabaseName("IX_Complaints_Status_CreatedAt");
        b.Entity<PlanItem>().HasIndex(x => new { x.PlanId, x.Status, x.ElementId })
            .HasDatabaseName("IX_PlanItems_PlanId_Status_ElementId");
        b.Entity<PlanItem>().HasIndex(x => new { x.ElementId, x.Status })
            .HasDatabaseName("IX_PlanItems_ElementId_Status");
        b.Entity<Inspection>().HasIndex(x => new { x.ElementId, x.InspectedAt })
            .HasDatabaseName("IX_Inspections_ElementId_InspectedAt");
        // Sector is also reached through Municipality. Cascading both is two delete
        // paths, which SQL Server rejects when creating the schema.
        b.Entity<NetworkElement>()
            .HasOne(x => x.Sector)
            .WithMany()
            .HasForeignKey(x => x.SectorId)
            .OnDelete(DeleteBehavior.Restrict);
        b.Entity<SettingEntry>().HasKey(x => x.Key);
        b.Entity<Complaint>().HasIndex(x => x.Number).IsUnique();
        b.Entity<WorkOrder>().HasIndex(x => x.Number).IsUnique();
        b.Entity<Contract>().HasIndex(x => x.Number).IsUnique();

        b.Entity<SurveyBatch>().HasOne(x => x.ImportedBy).WithMany().HasForeignKey(x => x.ImportedByUserId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<SurveyBatch>().HasOne(x => x.ApprovedBy).WithMany().HasForeignKey(x => x.ApprovedByUserId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Inspection>().HasOne(x => x.Inspector).WithMany().HasForeignKey(x => x.InspectorUserId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<PlanItem>().HasOne(x => x.CreatedBy).WithMany().HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<PlanItem>().HasOne(x => x.ApprovedBy).WithMany().HasForeignKey(x => x.ApprovedByUserId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Distress>().HasOne(x => x.Inspection).WithMany(x => x.Distresses).HasForeignKey(x => x.InspectionId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<Lane>().HasOne(x => x.Element).WithMany(x => x.Lanes).HasForeignKey(x => x.ElementId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<SampleUnit>().HasOne(x => x.Element).WithMany(x => x.Samples).HasForeignKey(x => x.ElementId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<CostLine>().HasOne(x => x.WorkOrder).WithMany(x => x.Costs).HasForeignKey(x => x.WorkOrderId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<SurveyReading>().HasOne(x => x.Batch).WithMany(x => x.Readings).HasForeignKey(x => x.BatchId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<AssetCheck>().HasOne(x => x.Asset).WithMany(x => x.Checks).HasForeignKey(x => x.AssetId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<Assignment>().HasOne(x => x.Contract).WithMany(x => x.Assignments).HasForeignKey(x => x.ContractId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<PlanItem>().HasOne(x => x.Plan).WithMany(x => x.Items).HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<MunicipalityBudget>().HasOne(x => x.Plan).WithMany(x => x.Budgets).HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<Inspection>().HasOne(x => x.Element).WithMany(x => x.Inspections).HasForeignKey(x => x.ElementId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<RoadAsset>().HasOne(x => x.Element).WithMany(x => x.Assets).HasForeignKey(x => x.ElementId).OnDelete(DeleteBehavior.Cascade);
    }
}
