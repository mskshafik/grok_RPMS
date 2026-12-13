using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace Rpms.Web.Controllers;

[Authorize(Policy = "Admin")]
public class SettingsController : Controller
{
    private readonly AppDbContext _db;
    private readonly AppConfig _config;
    private readonly ActivityLog _log;
    private readonly IConfiguration _configuration;
    public SettingsController(AppDbContext db, AppConfig config, ActivityLog log, IConfiguration configuration)
    {
        _db = db; _config = config; _log = log; _configuration = configuration;
    }

    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "الإعدادات";
        ViewData["Nav"] = "settings";
        ViewBag.Prices = await _db.UnitPrices.OrderBy(p => p.Treatment).ToListAsync();
        ViewBag.Org = await _config.Get("org.name", "إدارة الطرق والمحاور");
        var stored = await _config.Get(ApiKeys.SettingKey, "");
        var fromConfig = !string.IsNullOrWhiteSpace(_configuration["Security:ApiKey"]);
        var fromStore = !string.IsNullOrWhiteSpace(stored);
        ViewBag.ApiKeyConfigured = fromConfig || fromStore;
        ViewBag.ApiKeyStatus = (fromConfig, fromStore) switch
        {
            (true, true) => "المفتاح مُعدّ من Security:ApiKey ومن بصمة SHA-256 في قاعدة البيانات. القيمة لا تُعرض.",
            (true, false) => "المفتاح مُعدّ من Security:ApiKey (إعدادات التطبيق أو Azure App Settings) ولا يُخزَّن هنا.",
            (false, true) => "المفتاح مُعدّ ومخزّن كبصمة SHA-256 فقط. لن تُعرض القيمة.",
            _ => "لا يوجد مفتاح. أدخل مفتاحاً جديداً أو عيّن Security:ApiKey."
        };
        ViewBag.Stale = await _config.Int("survey.staleMonths", 24);
        ViewBag.Sla = new[]
        {
            await _config.Sla(TicketPriority.Critical),
            await _config.Sla(TicketPriority.High),
            await _config.Sla(TicketPriority.Medium),
            await _config.Sla(TicketPriority.Low)
        };
        ViewBag.Rates = new[]
        {
            await _config.Rate(RoadClass.A),
            await _config.Rate(RoadClass.B),
            await _config.Rate(RoadClass.C),
            await _config.Rate(RoadClass.D)
        };
        return View();
    }

    [HttpPost]
    public async Task<IActionResult> Save(string org, int stale, int slaCritical, int slaHigh, int slaMedium, int slaLow, decimal rateA, decimal rateB, decimal rateC, decimal rateD, string? apiKey, List<int> priceId, List<decimal> price)
    {
        await _config.Set("org.name", org?.Trim() ?? "");
        await _config.Set("survey.staleMonths", Math.Max(1, stale).ToString());
        await _config.Set("sla.critical", Math.Max(1, slaCritical).ToString());
        await _config.Set("sla.high", Math.Max(1, slaHigh).ToString());
        await _config.Set("sla.medium", Math.Max(1, slaMedium).ToString());
        await _config.Set("sla.low", Math.Max(1, slaLow).ToString());
        await _config.Set("forecast.rate.A", rateA.ToString(System.Globalization.CultureInfo.InvariantCulture));
        await _config.Set("forecast.rate.B", rateB.ToString(System.Globalization.CultureInfo.InvariantCulture));
        await _config.Set("forecast.rate.C", rateC.ToString(System.Globalization.CultureInfo.InvariantCulture));
        await _config.Set("forecast.rate.D", rateD.ToString(System.Globalization.CultureInfo.InvariantCulture));
        string? keyError = null;
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            var trimmed = apiKey.Trim();
            if (trimmed.Length is < 8 or > 200)
                keyError = "لم يُحفظ المفتاح: استخدم 8 أحرف على الأقل و 200 على الأكثر.";
            else
            {
                await _config.Set(ApiKeys.SettingKey, ApiKeys.Hash(trimmed));
                _log.Add(User, "تدوير", "مفتاح", "api.key", "استُبدلت بصمة مفتاح الواجهة البرمجية دون تخزين النص");
            }
        }
        var prices = await _db.UnitPrices.ToListAsync();
        for (int i = 0; i < priceId.Count && i < price.Count; i++)
        {
            var row = prices.FirstOrDefault(p => p.Id == priceId[i]);
            if (row is not null) row.PricePerM2 = price[i];
        }
        _log.Add(User, "تعديل", "إعدادات", "system", "تحديث المهل والأسعار ومعدلات التدهور");
        await _db.SaveChangesAsync();
        if (keyError is not null) TempData["Err"] = keyError;
        else TempData["Ok"] = "حُفظت الإعدادات.";
        return RedirectToAction(nameof(Index));
    }
}

[Authorize(Policy = "Admin")]
public class UsersController : Controller
{
    private readonly AppDbContext _db;
    private readonly ActivityLog _log;
    public UsersController(AppDbContext db, ActivityLog log) { _db = db; _log = log; }

    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "المستخدمون";
        ViewData["Nav"] = "users";
        return View(await _db.Users.OrderBy(u => u.Role).ThenBy(u => u.FullName).ToListAsync());
    }

    [HttpPost]
    public async Task<IActionResult> Create(string fullName, string userName, string password, AppRole role)
    {
        userName = (userName ?? "").Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(fullName) || string.IsNullOrWhiteSpace(userName) || string.IsNullOrWhiteSpace(password) || password.Length < 8)
        { TempData["Err"] = "الاسم واسم الدخول وكلمة مرور من 8 أحرف مطلوبة."; return RedirectToAction(nameof(Index)); }
        if (await _db.Users.AnyAsync(u => u.UserName == userName))
        { TempData["Err"] = "اسم الدخول مستخدم."; return RedirectToAction(nameof(Index)); }
        var user = new AppUser { FullName = fullName.Trim(), UserName = userName, Role = role, IsActive = true, CreatedAt = Clock.Now };
        user.PasswordHash = new PasswordHasher<AppUser>().HashPassword(user, password);
        _db.Users.Add(user);
        _log.Add(User, "إنشاء", "مستخدم", userName, Labels.Role(role));
        await _db.SaveChangesAsync();
        TempData["Ok"] = "أُضيف المستخدم.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Toggle(int id)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == id);
        if (user is null) return NotFound();
        if (user.Id == User.Id()) { TempData["Err"] = "لا يمكن إيقاف حسابك الحالي."; return RedirectToAction(nameof(Index)); }
        user.IsActive = !user.IsActive;
        user.SecurityStamp = Guid.NewGuid().ToString("N");
        _log.Add(User, user.IsActive ? "تفعيل" : "إيقاف", "مستخدم", user.UserName, user.FullName);
        await _db.SaveChangesAsync();
        TempData["Ok"] = user.IsActive ? "فُعّل الحساب." : "أُوقف الحساب وأُبطلت جلساته.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Reset(int id, string password)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == id);
        if (user is null) return NotFound();
        if (string.IsNullOrWhiteSpace(password) || password.Length < 8) { TempData["Err"] = "كلمة المرور الجديدة 8 أحرف على الأقل."; return RedirectToAction(nameof(Index)); }
        user.PasswordHash = new PasswordHasher<AppUser>().HashPassword(user, password);
        user.SecurityStamp = Guid.NewGuid().ToString("N");
        _log.Add(User, "كلمة مرور", "مستخدم", user.UserName, "إعادة تعيين");
        await _db.SaveChangesAsync();
        TempData["Ok"] = "تغيّرت كلمة المرور وأُبطلت الجلسات السابقة.";
        return RedirectToAction(nameof(Index));
    }
}

[Authorize(Policy = "Admin")]
public class ActivityController : Controller
{
    private readonly AppDbContext _db;
    public ActivityController(AppDbContext db) => _db = db;

    public async Task<IActionResult> Index(string? q)
    {
        ViewData["Title"] = "سجل النشاط";
        ViewData["Nav"] = "activity";
        var list = await _db.Activities.AsNoTracking().OrderByDescending(a => a.At).Take(400).ToListAsync();
        if (!string.IsNullOrWhiteSpace(q))
            list = list.Where(a => ArabicText.Contains(a.UserName, q) || ArabicText.Contains(a.Action, q) || ArabicText.Contains(a.Entity, q) || ArabicText.Contains(a.Details, q) || ArabicText.Contains(a.EntityId, q)).ToList();
        ViewBag.Q = q;
        return View(list);
    }
}
