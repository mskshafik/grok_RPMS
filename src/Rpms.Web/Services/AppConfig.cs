namespace Rpms.Web.Services;

public class AppConfig
{
    private readonly AppDbContext _db;
    public AppConfig(AppDbContext db) => _db = db;

    public async Task<string> Get(string key, string fallback)
    {
        var row = await _db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == key);
        return string.IsNullOrWhiteSpace(row?.Value) ? fallback : row!.Value;
    }

    public async Task<int> Int(string key, int fallback)
    {
        var raw = await Get(key, fallback.ToString());
        return int.TryParse(raw, out var value) ? value : fallback;
    }

    public async Task<decimal> Dec(string key, decimal fallback)
    {
        var raw = await Get(key, fallback.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return decimal.TryParse(raw, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var value)
            ? value : fallback;
    }

    public async Task Set(string key, string value)
    {
        var row = await _db.Settings.FirstOrDefaultAsync(s => s.Key == key);
        if (row is null) _db.Settings.Add(new SettingEntry { Key = key, Value = value });
        else row.Value = value;
    }

    public async Task<int> Sla(TicketPriority priority)
    {
        var key = priority switch
        {
            TicketPriority.Critical => "sla.critical",
            TicketPriority.High => "sla.high",
            TicketPriority.Medium => "sla.medium",
            _ => "sla.low"
        };
        var fallback = priority switch
        {
            TicketPriority.Critical => 1,
            TicketPriority.High => 3,
            TicketPriority.Medium => 7,
            _ => 14
        };
        return Math.Max(1, await Int(key, fallback));
    }

    public async Task<decimal> Rate(RoadClass roadClass)
    {
        var key = roadClass switch
        {
            RoadClass.A => "forecast.rate.A",
            RoadClass.B => "forecast.rate.B",
            RoadClass.C => "forecast.rate.C",
            _ => "forecast.rate.D"
        };
        return await Dec(key, ForecastMath.DefaultRate(roadClass));
    }

    public async Task<Dictionary<TreatKind, decimal>> Prices()
    {
        var rows = await _db.UnitPrices.AsNoTracking().Where(p => p.IsActive).ToListAsync();
        return rows.GroupBy(p => p.Treatment).ToDictionary(g => g.Key, g => g.First().PricePerM2);
    }

    public async Task<decimal> Price(TreatKind treatment)
    {
        var prices = await Prices();
        return prices.TryGetValue(treatment, out var price) ? price : 0;
    }
}
