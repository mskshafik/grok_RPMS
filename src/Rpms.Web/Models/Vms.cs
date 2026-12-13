namespace Rpms.Web.Models;

public class ElementQuery
{
    public string? Q { get; set; }
    public int? M { get; set; }
    public int? S { get; set; }
    public ElementKind? K { get; set; }
    public OpStatus? O { get; set; }
    public CondBand? B { get; set; }
    public RoadClass? C { get; set; }
    public string? Age { get; set; }
    public bool Rec { get; set; }
    public int P { get; set; } = 1;
}

public class PagerVm
{
    public int Page { get; set; }
    public int Pages { get; set; }
    public int Total { get; set; }
}

public class DashboardVm
{
    public string Pulse { get; set; } = "";
    public int Elements { get; set; }
    public decimal LengthKm { get; set; }
    public decimal AreaM2 { get; set; }
    public int Sections { get; set; }
    public int Intersections { get; set; }
    public int Regions { get; set; }
    public int Locals { get; set; }
    public decimal? AvgUdi { get; set; }
    public decimal? MinUdi { get; set; }
    public decimal? MaxUdi { get; set; }
    public int Assessed { get; set; }
    public decimal Compliance { get; set; }
    public int ComplianceDone { get; set; }
    public int ComplianceDue { get; set; }
    public int Poor { get; set; }
    public decimal PoorPct { get; set; }
    public int OpenComplaints { get; set; }
    public int OverdueComplaints { get; set; }
    public int NewComplaints { get; set; }
    public int OpenOrders { get; set; }
    public int OverdueOrders { get; set; }
    public int PreventiveDue { get; set; }
    public int PreventiveSoon { get; set; }
    public int Inspections7 { get; set; }
    public decimal SurveyFreshPct { get; set; }
    public int StaleMonths { get; set; }
    public List<BandSlice> Bands { get; set; } = new();
    public List<AlertVm> Alerts { get; set; } = new();
    public List<MuniStat> Municipalities { get; set; } = new();
    public List<SectorStat> Sectors { get; set; } = new();
    public List<KindStat> Kinds { get; set; } = new();
    public PlanSnap Plan { get; set; } = new();
}

public class BandSlice
{
    public CondBand Band { get; set; }
    public string Name { get; set; } = "";
    public int Count { get; set; }
    public decimal Pct { get; set; }
    public string Color { get; set; } = "#94a3b8";
}

public class AlertVm
{
    public string Level { get; set; } = "info";
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public string Meta { get; set; } = "";
    public string Url { get; set; } = "#";
}

public class MuniStat
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int Count { get; set; }
    public decimal? Avg { get; set; }
    public int Excellent { get; set; }
    public int Good { get; set; }
    public int Acceptable { get; set; }
    public int Poor { get; set; }
    public int Assessed { get; set; }
}

public class SectorStat
{
    public string Name { get; set; } = "";
    public int Count { get; set; }
    public decimal? Avg { get; set; }
}

public class KindStat
{
    public string Name { get; set; } = "";
    public int Count { get; set; }
    public decimal? Avg { get; set; }
    public string Unit { get; set; } = "";
}

public class PlanSnap
{
    public int Year { get; set; }
    public decimal Budget { get; set; }
    public decimal Approved { get; set; }
    public decimal Proposed { get; set; }
    public decimal Executed { get; set; }
    public decimal Remaining { get; set; }
    public decimal Ratio { get; set; }
}

public class ForecastVm
{
    public string Scenario { get; set; } = "none";
    public int Horizon { get; set; } = 10;
    public decimal AvgNow { get; set; }
    public decimal AvgYear10 { get; set; }
    public decimal NoneAvg10 { get; set; }
    public decimal PlanAvg10 { get; set; }
    public decimal HoldAvg10 { get; set; }
    public decimal BudgetToHold { get; set; }
    public decimal AnnualHold { get; set; }
    public List<YearBand> Years { get; set; } = new();
    public List<RiskRow> Risks { get; set; } = new();
}

public class YearBand
{
    public int Year { get; set; }
    public int Excellent { get; set; }
    public int Good { get; set; }
    public int Acceptable { get; set; }
    public int Poor { get; set; }
    public int Total => Excellent + Good + Acceptable + Poor;
}

public class RiskRow
{
    public int ElementId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Municipality { get; set; } = "";
    public decimal UdiNow { get; set; }
    public int YearPoor { get; set; }
    public decimal UdiThen { get; set; }
    public string Treatment { get; set; } = "";
    public decimal Cost { get; set; }
}

public class AssistantVm
{
    public string Text { get; set; } = "";
    public List<string> Headers { get; set; } = new();
    public List<List<string>> Rows { get; set; } = new();
    public bool Limited { get; set; }
}

public class ReportVm
{
    public string Key { get; set; } = "";
    public string Title { get; set; } = "";
    public string Question { get; set; } = "";
    public List<string> Headers { get; set; } = new();
    public List<List<string>> Rows { get; set; } = new();
    public string Note { get; set; } = "";
}

public class SearchHit
{
    public string Title { get; set; } = "";
    public string Meta { get; set; } = "";
    public string Url { get; set; } = "";
}

public class ElementPage
{
    public NetworkElement Element { get; set; } = null!;
    public List<Complaint> Complaints { get; set; } = new();
    public List<WorkOrder> Orders { get; set; } = new();
    public List<Assignment> Assignments { get; set; } = new();
    public List<PlanItem> Items { get; set; } = new();
    public List<PcrSnapshot> Pcr { get; set; } = new();
    public List<Municipality> Municipalities { get; set; } = new();
    public List<District> Districts { get; set; } = new();
}

public class MuniBudgetRow
{
    public int MunicipalityId { get; set; }
    public string Name { get; set; } = "";
    public decimal Budget { get; set; }
    public decimal Approved { get; set; }
    public decimal Proposed { get; set; }
    public decimal Executed { get; set; }
    public decimal Remaining => Budget - Approved;
    public decimal Ratio => Approved <= 0 ? 0 : Math.Round(Executed / Approved * 100m, 1);
}
