namespace Rpms.Web.Services;

public class ForecastService
{
    private readonly AppDbContext _db;
    private readonly AppConfig _config;
    public ForecastService(AppDbContext db, AppConfig config)
    {
        _db = db;
        _config = config;
    }

    public async Task<ForecastVm> Build(string scenario)
    {
        if (scenario is not ("none" or "plan" or "hold")) scenario = "none";
        var rateByClass = new Dictionary<RoadClass, decimal>();
        foreach (var roadClass in Enum.GetValues<RoadClass>())
            rateByClass[roadClass] = await _config.Rate(roadClass);

        var elements = await _db.Elements.AsNoTracking()
            .Where(e => e.Udi != null && e.AreaM2 > 0 && e.Status == OpStatus.Active)
            .Select(e => new ForecastElement
            {
                Id = e.Id,
                Code = e.Code,
                Name = e.Name,
                Municipality = e.Municipality != null ? e.Municipality.Name : "",
                Class = e.Class,
                AreaM2 = e.AreaM2,
                Udi = e.Udi ?? 0
            })
            .ToListAsync();
        var prices = await _config.Prices();
        int year = Clock.Today.Year;
        var planned = await _db.PlanItems.AsNoTracking()
            .Where(i => i.Plan!.Year == year && (i.Status == ItemStatus.Approved || i.Status == ItemStatus.InExecution))
            .ToListAsync();
        var planByElement = planned.GroupBy(i => i.ElementId).ToDictionary(g => g.Key, g => g.OrderByDescending(i => i.Priority).First());

        (decimal Value, decimal Cost) Project(ForecastElement element, string mode, int atYear)
        {
            decimal start = element.Udi;
            decimal rate = rateByClass[element.Class];
            if (mode == "plan" && planByElement.TryGetValue(element.Id, out var item) && atYear >= 1)
            {
                decimal improved = TreatMatrix.AfterTreatment(start, item.Treatment);
                return (ForecastMath.Project(improved, rate, atYear - 1), 0);
            }
            if (mode != "hold") return (ForecastMath.Project(start, rate, atYear), 0);

            decimal value = start;
            decimal cost = 0;
            for (int y = 1; y <= atYear; y++)
            {
                value -= rate;
                if (value >= 70) continue;
                var treatment = TreatMatrix.Suggest(value);
                if (treatment == TreatKind.Monitor) continue;
                decimal price = prices.TryGetValue(treatment, out var found) ? found : 0;
                cost += element.AreaM2 * price;
                value = TreatMatrix.AfterTreatment(value, treatment);
            }
            return (Math.Max(0, Math.Round(value, 1)), cost);
        }

        decimal Weighted(string mode, int atYear)
        {
            decimal area = elements.Sum(e => e.AreaM2);
            if (area <= 0) return 0;
            return Math.Round(elements.Sum(e => Project(e, mode, atYear).Value * e.AreaM2) / area, 1);
        }

        var years = new List<YearBand>();
        for (int y = 0; y <= 10; y++)
        {
            var slice = new YearBand { Year = Clock.Today.Year + y };
            foreach (var element in elements)
            {
                switch (Bands.Of(Project(element, scenario, y).Value))
                {
                    case CondBand.Excellent: slice.Excellent++; break;
                    case CondBand.Good: slice.Good++; break;
                    case CondBand.Acceptable: slice.Acceptable++; break;
                    default: slice.Poor++; break;
                }
            }
            years.Add(slice);
        }

        decimal holdBudget = elements.Sum(e => Project(e, "hold", 10).Cost);
        var risks = new List<RiskRow>();
        foreach (var element in elements)
        {
            int yearPoor = 0;
            decimal then = element.Udi;
            for (int y = 1; y <= 10; y++)
            {
                then = Project(element, "none", y).Value;
                if (then < 55) { yearPoor = y; break; }
            }
            if (yearPoor == 0) continue;
            var treatment = TreatMatrix.Suggest(element.Udi);
            decimal price = prices.TryGetValue(treatment, out var found) ? found : 0;
            risks.Add(new RiskRow
            {
                ElementId = element.Id,
                Code = element.Code,
                Name = element.Name,
                Municipality = element.Municipality,
                UdiNow = element.Udi,
                YearPoor = Clock.Today.Year + yearPoor,
                UdiThen = then,
                Treatment = Labels.Treat(treatment),
                Cost = Math.Round(element.AreaM2 * price, 0)
            });
        }

        decimal none10 = Weighted("none", 10);
        decimal plan10 = Weighted("plan", 10);
        decimal hold10 = Weighted("hold", 10);
        return new ForecastVm
        {
            Scenario = scenario,
            AvgNow = Weighted("none", 0),
            AvgYear10 = scenario switch { "plan" => plan10, "hold" => hold10, _ => none10 },
            NoneAvg10 = none10,
            PlanAvg10 = plan10,
            HoldAvg10 = hold10,
            BudgetToHold = Math.Round(holdBudget, 0),
            AnnualHold = Math.Round(holdBudget / 10m, 0),
            Years = years,
            Risks = risks.OrderBy(r => r.YearPoor).ThenBy(r => r.UdiNow).Take(20).ToList()
        };
    }

    sealed class ForecastElement
    {
        public int Id { get; set; }
        public string Code { get; set; } = "";
        public string Name { get; set; } = "";
        public string Municipality { get; set; } = "";
        public RoadClass Class { get; set; }
        public decimal AreaM2 { get; set; }
        public decimal Udi { get; set; }
    }
}
