using Rpms.Domain;
using Xunit;

namespace Rpms.Tests;

public class CalculationTests
{
    [Fact]
    public void Empty_sample_is_excellent()
    {
        var r = PciMath.Compute(225, Array.Empty<(int, string, double)>());
        Assert.Equal(100, r.Pci);
        Assert.Equal(CondBand.Excellent, r.Band);
    }

    [Fact]
    public void Light_weathering_stays_high()
    {
        var r = PciMath.Compute(225, new[] { (19, "L", 8d) });
        Assert.InRange(r.Pci, 85, 99);
    }

    [Fact]
    public void Severe_alligator_and_potholes_drop_pci()
    {
        var r = PciMath.Compute(225, new[] { (1, "H", 40d), (13, "H", 6d), (10, "M", 30d) });
        Assert.InRange(r.Pci, 0, 55);
        Assert.True(r.MaxCdv > 40);
    }

    [Fact]
    public void More_distress_never_raises_pci()
    {
        var light = PciMath.Compute(225, new[] { (1, "L", 5d) });
        var heavy = PciMath.Compute(225, new[] { (1, "L", 5d), (1, "H", 20d) });
        Assert.True(heavy.Pci <= light.Pci);
    }

    [Fact]
    public void Section_weighting_uses_area()
    {
        var weighted = PciMath.Weighted(new[] { (80m, 200m), (60m, 100m) });
        Assert.Equal(73.3m, weighted);
    }

    [Fact]
    public void Pcr_good_road_is_high_and_failed_road_is_low()
    {
        var good = PcrMath.Compute(1.2, 3, 2, 0.35, 62);
        var bad = PcrMath.Compute(5.2, 42, 16, 1.6, 22);
        Assert.InRange(good.Pcr, 80, 100);
        Assert.InRange(bad.Pcr, 0, 40);
        Assert.True(good.Safety > bad.Safety);
        Assert.Contains("سلامة", bad.Interpretation);
    }

    [Fact]
    public void Treatment_matrix_and_forecast_are_monotonic()
    {
        Assert.Equal(TreatKind.Monitor, TreatMatrix.Suggest(90));
        Assert.Equal(TreatKind.CrackSeal, TreatMatrix.Suggest(75));
        Assert.Equal(TreatKind.ThinOverlay, TreatMatrix.Suggest(60));
        Assert.Equal(TreatKind.MillOverlay, TreatMatrix.Suggest(45));
        Assert.Equal(TreatKind.Reconstruction, TreatMatrix.Suggest(30));
        Assert.True(TreatMatrix.AfterTreatment(50, TreatKind.Reconstruction) > TreatMatrix.AfterTreatment(50, TreatKind.Patching));
        Assert.True(ForecastMath.Project(80, 4, 5) < ForecastMath.Project(80, 4, 1));
    }

    [Fact]
    public void Separation_of_duties_blocks_self_approval()
    {
        Assert.False(Duties.CanApprove(4, 4));
        Assert.True(Duties.CanApprove(2, 4));
    }

    [Fact]
    public void Arabic_search_folds_alef_and_teh()
    {
        Assert.True(ArabicText.Contains("بلدية الروضة", "الروضه"));
        Assert.True(ArabicText.Contains("طريق الأمير", "الامير"));
        Assert.False(ArabicText.Contains("نمار", "الخرج"));
    }

    [Fact]
    public void Survey_rules_flag_range_errors_and_duplicates()
    {
        var bad = SurveyRules.Evaluate("X", false, true, 20, 120, -1, 0, 5, true);
        Assert.Contains(bad, f => f.IsError);
        var ok = SurveyRules.Evaluate("R-0001", true, false, 2.1m, 8, 4, 0.4m, 55, false);
        Assert.DoesNotContain(ok, f => f.IsError);
    }

    [Fact]
    public void Bands_match_operating_thresholds()
    {
        Assert.Equal(CondBand.Excellent, Bands.Of(85));
        Assert.Equal(CondBand.Good, Bands.Of(70));
        Assert.Equal(CondBand.Acceptable, Bands.Of(55));
        Assert.Equal(CondBand.Poor, Bands.Of(54.9m));
        Assert.Equal(CondBand.Unknown, Bands.Of(null));
    }
}
