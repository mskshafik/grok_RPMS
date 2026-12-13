namespace Rpms.Web.Services;

public class ConditionService
{
    private readonly AppDbContext _db;
    public ConditionService(AppDbContext db) => _db = db;

    public async Task RecomputePci(int elementId)
    {
        var element = await _db.Elements.FirstAsync(e => e.Id == elementId);
        var inspections = await _db.Inspections.Where(i => i.ElementId == elementId).ToListAsync();
        if (inspections.Count == 0) return;
        var latest = inspections
            .GroupBy(i => string.IsNullOrWhiteSpace(i.SampleCode) ? "one-" + i.Id : i.SampleCode)
            .Select(g => g.OrderByDescending(i => i.InspectedAt).ThenByDescending(i => i.Id).First())
            .ToList();
        var pci = PciMath.Weighted(latest.Select(i => (i.Pci, i.SampleAreaM2)));
        element.LastInspectionAt = latest.Max(i => i.InspectedAt);
        ElementCondition.ApplyMeasurement(element, pci, null, null);
    }

    public async Task ApplySurvey(SurveyReading reading, DateTime surveyDate)
    {
        if (reading.ElementId is not int id) return;
        if (reading.Iri is null || reading.CrackingPct is null || reading.RutMm is null || reading.DeflectionMm is null || reading.Friction is null)
            return;
        var element = await _db.Elements.FirstAsync(e => e.Id == id);
        var result = PcrMath.Compute(
            (double)reading.Iri.Value,
            (double)reading.CrackingPct.Value,
            (double)reading.RutMm.Value,
            (double)reading.DeflectionMm.Value,
            (double)reading.Friction.Value);
        element.LastSurveyAt = surveyDate;
        ElementCondition.ApplyMeasurement(element, null, (decimal)result.Pcr, (decimal)result.Safety);
        _db.PcrSnapshots.Add(new PcrSnapshot
        {
            ElementId = element.Id,
            ReadingId = reading.Id == 0 ? null : reading.Id,
            ComputedAt = Clock.Now,
            Ride = (decimal)result.Ride,
            Crack = (decimal)result.Crack,
            Rut = (decimal)result.Rut,
            Structural = (decimal)result.Structural,
            Pcr = (decimal)result.Pcr,
            Safety = (decimal)result.Safety,
            Interpretation = result.Interpretation
        });
    }
}
