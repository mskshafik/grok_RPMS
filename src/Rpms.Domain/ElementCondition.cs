namespace Rpms.Domain;

public static class ElementCondition
{
    public static void SetGis(NetworkElement element, decimal? udi)
    {
        element.Udi = udi;
        element.Source = udi.HasValue ? CondSource.Gis : CondSource.None;
        element.Band = Bands.Of(udi);
    }

    public static void ApplyMeasurement(NetworkElement element, decimal? pci, decimal? pcr, decimal? safety)
    {
        decimal? gis = element.Source == CondSource.Gis ? element.Udi : null;
        if (pci.HasValue) element.Pci = Math.Round(pci.Value, 1);
        if (pcr.HasValue) element.Pcr = Math.Round(pcr.Value, 1);
        if (safety.HasValue) element.SafetyIndex = Math.Round(safety.Value, 1);

        if (element.Pci.HasValue && element.Pcr.HasValue)
        {
            element.Udi = Math.Round(element.Pci.Value * 0.5m + element.Pcr.Value * 0.5m, 1);
            element.Source = CondSource.Blend;
        }
        else if (element.Pci.HasValue)
        {
            element.Udi = element.Pci;
            element.Source = CondSource.Pci;
        }
        else if (element.Pcr.HasValue && gis.HasValue)
        {
            element.Udi = Math.Round(gis.Value * 0.4m + element.Pcr.Value * 0.6m, 1);
            element.Source = CondSource.Blend;
        }
        else if (element.Pcr.HasValue)
        {
            element.Udi = element.Pcr;
            element.Source = CondSource.Pcr;
        }

        element.Band = Bands.Of(element.Udi);
    }

    public static void ApplyTreatment(NetworkElement element, TreatKind treatment, DateTime when, string? contractRef)
    {
        var current = element.Udi ?? element.Pci ?? 60m;
        element.Udi = TreatMatrix.AfterTreatment(current, treatment);
        if (element.Pci.HasValue)
            element.Pci = TreatMatrix.AfterTreatment(element.Pci.Value, treatment);
        element.Band = Bands.Of(element.Udi);
        element.Source = CondSource.Treatment;
        element.LastTreatment = treatment;
        element.LastTreatmentAt = when;
        if (!string.IsNullOrWhiteSpace(contractRef))
            element.LastContractRef = contractRef;
    }
}
