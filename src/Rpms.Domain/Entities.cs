namespace Rpms.Domain;

public class AppUser
{
    public int Id { get; set; }
    public string FullName { get; set; } = "";
    public string UserName { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public AppRole Role { get; set; }
    public bool IsActive { get; set; } = true;
    public string SecurityStamp { get; set; } = Guid.NewGuid().ToString("N");
    public DateTime CreatedAt { get; set; }
}

public class Sector
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public ICollection<Municipality> Municipalities { get; set; } = new List<Municipality>();
}

public class Municipality
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int SectorId { get; set; }
    public Sector? Sector { get; set; }
    public double CenterLat { get; set; }
    public double CenterLng { get; set; }
    public ICollection<District> Districts { get; set; } = new List<District>();
}

public class District
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int MunicipalityId { get; set; }
    public Municipality? Municipality { get; set; }
}

public class FieldTeam
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int? MunicipalityId { get; set; }
    public Municipality? Municipality { get; set; }
}

public class NetworkElement
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public ElementKind Kind { get; set; }
    public RoadClass Class { get; set; }
    public SurfaceKind Surface { get; set; } = SurfaceKind.Asphalt;
    public OpStatus Status { get; set; } = OpStatus.Active;
    public int MunicipalityId { get; set; }
    public Municipality? Municipality { get; set; }
    public int? DistrictId { get; set; }
    public District? District { get; set; }
    public int SectorId { get; set; }
    public Sector? Sector { get; set; }
    public string FromPoint { get; set; } = "";
    public string ToPoint { get; set; } = "";
    public decimal LengthKm { get; set; }
    public decimal WidthM { get; set; }
    public decimal AreaM2 { get; set; }
    public int LaneCount { get; set; }
    public double Lat { get; set; }
    public double Lng { get; set; }
    /// <summary>GeoJSON Feature (LineString or Polygon) in WGS84. Empty until seed or startup backfill.</summary>
    public string GeoJson { get; set; } = "";
    public decimal? Udi { get; set; }
    public decimal? Pci { get; set; }
    public decimal? Pcr { get; set; }
    public decimal? SafetyIndex { get; set; }
    public CondBand Band { get; set; }
    public CondSource Source { get; set; }
    public DateTime? LastSurveyAt { get; set; }
    public DateTime? LastInspectionAt { get; set; }
    public TreatKind? LastTreatment { get; set; }
    public DateTime? LastTreatmentAt { get; set; }
    public string LastContractRef { get; set; } = "";
    public string Notes { get; set; } = "";
    public ICollection<Lane> Lanes { get; set; } = new List<Lane>();
    public ICollection<Inspection> Inspections { get; set; } = new List<Inspection>();
    public ICollection<SampleUnit> Samples { get; set; } = new List<SampleUnit>();
    public ICollection<RoadAsset> Assets { get; set; } = new List<RoadAsset>();
}

public class Lane
{
    public int Id { get; set; }
    public int ElementId { get; set; }
    public NetworkElement? Element { get; set; }
    public int Number { get; set; }
    public LaneDir Direction { get; set; }
    public LaneUse Use { get; set; }
    public decimal WidthM { get; set; }
    public string ConditionNote { get; set; } = "";
}

public class SampleUnit
{
    public int Id { get; set; }
    public int ElementId { get; set; }
    public NetworkElement? Element { get; set; }
    public string Code { get; set; } = "";
    public decimal AreaM2 { get; set; } = 225;
    public bool IsRequired { get; set; } = true;
}

public class Inspection
{
    public int Id { get; set; }
    public int ElementId { get; set; }
    public NetworkElement? Element { get; set; }
    public string SampleCode { get; set; } = "";
    public decimal SampleAreaM2 { get; set; }
    public decimal Pci { get; set; }
    public CondBand Band { get; set; }
    public string Notes { get; set; } = "";
    public int? InspectorUserId { get; set; }
    public AppUser? Inspector { get; set; }
    public DateTime InspectedAt { get; set; }
    public ICollection<Distress> Distresses { get; set; } = new List<Distress>();
}

public class Distress
{
    public int Id { get; set; }
    public int InspectionId { get; set; }
    public Inspection? Inspection { get; set; }
    public int Code { get; set; }
    public string Severity { get; set; } = "L";
    public decimal Quantity { get; set; }
    public string Unit { get; set; } = "";
    public decimal Density { get; set; }
    public decimal DeductValue { get; set; }
}

public class SurveyBatch
{
    public int Id { get; set; }
    public string Number { get; set; } = "";
    public string Title { get; set; } = "";
    public string Agency { get; set; } = "";
    public string DeviceName { get; set; } = "";
    public DateTime? CalibrationDate { get; set; }
    public DateTime SurveyDate { get; set; }
    public int ImportedByUserId { get; set; }
    public AppUser? ImportedBy { get; set; }
    public DateTime ImportedAt { get; set; }
    public BatchStatus Status { get; set; } = BatchStatus.Imported;
    public int ReadingCount { get; set; }
    public int ErrorCount { get; set; }
    public int WarningCount { get; set; }
    public int? ApprovedByUserId { get; set; }
    public AppUser? ApprovedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string DecisionNote { get; set; } = "";
    public ICollection<SurveyReading> Readings { get; set; } = new List<SurveyReading>();
}

public class SurveyReading
{
    public int Id { get; set; }
    public int BatchId { get; set; }
    public SurveyBatch? Batch { get; set; }
    public int? ElementId { get; set; }
    public NetworkElement? Element { get; set; }
    public string ElementCode { get; set; } = "";
    public decimal? Iri { get; set; }
    public decimal? CrackingPct { get; set; }
    public decimal? RutMm { get; set; }
    public decimal? DeflectionMm { get; set; }
    public decimal? Friction { get; set; }
    public bool IsValid { get; set; }
    public string Flags { get; set; } = "";
}

public class PcrSnapshot
{
    public int Id { get; set; }
    public int ElementId { get; set; }
    public NetworkElement? Element { get; set; }
    public int? ReadingId { get; set; }
    public DateTime ComputedAt { get; set; }
    public decimal Ride { get; set; }
    public decimal Crack { get; set; }
    public decimal Rut { get; set; }
    public decimal Structural { get; set; }
    public decimal Pcr { get; set; }
    public decimal Safety { get; set; }
    public string Interpretation { get; set; } = "";
}

public class Contract
{
    public int Id { get; set; }
    public string Number { get; set; } = "";
    public string Title { get; set; } = "";
    public string Contractor { get; set; } = "";
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public decimal Value { get; set; }
    public bool IsClosed { get; set; }
    public string Notes { get; set; } = "";
    public ICollection<Assignment> Assignments { get; set; } = new List<Assignment>();
}

public class Assignment
{
    public int Id { get; set; }
    public int ContractId { get; set; }
    public Contract? Contract { get; set; }
    public int ElementId { get; set; }
    public NetworkElement? Element { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public string Notes { get; set; } = "";
}

public class UnitPrice
{
    public int Id { get; set; }
    public TreatKind Treatment { get; set; }
    public string Name { get; set; } = "";
    public decimal PricePerM2 { get; set; }
    public bool IsActive { get; set; } = true;
}

public class AnnualPlan
{
    public int Id { get; set; }
    public int Year { get; set; }
    public string Title { get; set; } = "";
    public decimal TotalBudget { get; set; }
    public ICollection<PlanItem> Items { get; set; } = new List<PlanItem>();
    public ICollection<MunicipalityBudget> Budgets { get; set; } = new List<MunicipalityBudget>();
}

public class MunicipalityBudget
{
    public int Id { get; set; }
    public int PlanId { get; set; }
    public AnnualPlan? Plan { get; set; }
    public int MunicipalityId { get; set; }
    public Municipality? Municipality { get; set; }
    public decimal Amount { get; set; }
}

public class PlanItem
{
    public int Id { get; set; }
    public int PlanId { get; set; }
    public AnnualPlan? Plan { get; set; }
    public int ElementId { get; set; }
    public NetworkElement? Element { get; set; }
    public TreatKind Treatment { get; set; }
    public decimal AreaM2 { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal Cost { get; set; }
    public decimal? ConditionAtPlan { get; set; }
    public decimal Priority { get; set; }
    public ItemStatus Status { get; set; } = ItemStatus.Proposed;
    public int CreatedByUserId { get; set; }
    public AppUser? CreatedBy { get; set; }
    public int? ApprovedByUserId { get; set; }
    public AppUser? ApprovedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public int? WorkOrderId { get; set; }
}

public class PreventiveSchedule
{
    public int Id { get; set; }
    public int ElementId { get; set; }
    public NetworkElement? Element { get; set; }
    public string Title { get; set; } = "";
    public TreatKind Treatment { get; set; }
    public int IntervalMonths { get; set; }
    public DateTime? LastDone { get; set; }
    public DateTime NextDue { get; set; }
    public bool IsActive { get; set; } = true;
}

public class Complaint
{
    public int Id { get; set; }
    public string Number { get; set; } = "";
    public string Title { get; set; } = "";
    public TicketKind Kind { get; set; }
    public TicketPriority Priority { get; set; }
    public TicketStatus Status { get; set; } = TicketStatus.New;
    public int ElementId { get; set; }
    public NetworkElement? Element { get; set; }
    public string Description { get; set; } = "";
    public string ReporterName { get; set; } = "";
    public string ReporterPhone { get; set; } = "";
    public int? TeamId { get; set; }
    public FieldTeam? Team { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? RespondedAt { get; set; }
    public DateTime? ClosedAt { get; set; }
    public int SlaDays { get; set; }
    public int? WorkOrderId { get; set; }
}

public class WorkOrder
{
    public int Id { get; set; }
    public string Number { get; set; } = "";
    public string Title { get; set; } = "";
    public int ElementId { get; set; }
    public NetworkElement? Element { get; set; }
    public OrderSource Source { get; set; }
    public int? SourceRefId { get; set; }
    public OrderStatus Status { get; set; } = OrderStatus.Draft;
    public TreatKind Treatment { get; set; }
    public string Contractor { get; set; } = "";
    public int? ContractId { get; set; }
    public Contract? Contract { get; set; }
    public decimal PlannedArea { get; set; }
    public decimal ExecutedArea { get; set; }
    public int ProgressPct { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? DueAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public int CreatedByUserId { get; set; }
    public string Notes { get; set; } = "";
    public ICollection<CostLine> Costs { get; set; } = new List<CostLine>();
}

public class CostLine
{
    public int Id { get; set; }
    public int WorkOrderId { get; set; }
    public WorkOrder? WorkOrder { get; set; }
    public CostKind Kind { get; set; }
    public string Description { get; set; } = "";
    public decimal Quantity { get; set; }
    public string Unit { get; set; } = "";
    public decimal UnitCost { get; set; }
    public decimal Total { get; set; }
}

public class RoadAsset
{
    public int Id { get; set; }
    public int ElementId { get; set; }
    public NetworkElement? Element { get; set; }
    public AssetKind Kind { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public AssetState Condition { get; set; } = AssetState.Good;
    public DateTime? LastInspectionAt { get; set; }
    public int IntervalDays { get; set; } = 180;
    public string Notes { get; set; } = "";
    public ICollection<AssetCheck> Checks { get; set; } = new List<AssetCheck>();
}

public class AssetCheck
{
    public int Id { get; set; }
    public int AssetId { get; set; }
    public RoadAsset? Asset { get; set; }
    public DateTime At { get; set; }
    public AssetState Previous { get; set; }
    public AssetState Current { get; set; }
    public string Notes { get; set; } = "";
    public int? UserId { get; set; }
}

public class SettingEntry
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
}

public class ActivityEntry
{
    public int Id { get; set; }
    public int? UserId { get; set; }
    public string UserName { get; set; } = "";
    public string Action { get; set; } = "";
    public string Entity { get; set; } = "";
    public string EntityId { get; set; } = "";
    public string Details { get; set; } = "";
    public DateTime At { get; set; }
}

public class AiLog
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public string Question { get; set; } = "";
    public string Answer { get; set; } = "";
    public string TableJson { get; set; } = "";
    public DateTime At { get; set; }
}
