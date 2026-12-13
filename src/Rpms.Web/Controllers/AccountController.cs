using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace Rpms.Web.Controllers;

public class AccountController : Controller
{
    private const string InvalidMessage = "اسم المستخدم أو كلمة المرور غير صحيحة، أو أن الحساب موقوف.";
    private const string LockedMessage = "الحساب موقوف مؤقتاً لكثرة المحاولات الفاشلة. حاول مرة أخرى بعد قليل.";

    private readonly AppDbContext _db;
    private readonly ActivityLog _log;
    private readonly IWebHostEnvironment _env;
    private readonly SecurityOptions _security;

    public AccountController(AppDbContext db, ActivityLog log, IWebHostEnvironment env, IOptions<SecurityOptions> security)
    {
        _db = db;
        _log = log;
        _env = env;
        _security = security.Value;
    }

    private bool ShowDemoCredentials => _env.IsDevelopment() || _security.EnableDemoMode;

    private int FailureLimit => _security.LockoutFailures < 1
        ? LoginSecurity.DefaultFailures
        : Math.Min(_security.LockoutFailures, 50);

    private int LockoutWindowMinutes => _security.LockoutMinutes < 1
        ? LoginSecurity.DefaultMinutes
        : Math.Min(_security.LockoutMinutes, 24 * 60);

    [AllowAnonymous]
    [AcceptVerbs("GET", "HEAD")]
    [Route("/account/login")]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true) return RedirectToAction("Index", "Home");
        PrepareLogin(returnUrl);
        return View();
    }

    [AllowAnonymous]
    [HttpPost("/account/login")]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> Login(string userName, string password, string? returnUrl = null)
    {
        userName = (userName ?? "").Trim();
        if (userName.Length > 80) userName = userName[..80];
        password ??= "";

        if (await IsLockedAsync(userName))
        {
            PrepareLogin(returnUrl);
            ViewData["Error"] = LockedMessage;
            return View();
        }

        var user = await _db.Users.FirstOrDefaultAsync(u => u.UserName == userName);
        var hasher = new PasswordHasher<AppUser>();
        var failed = user is null || !user.IsActive
            || hasher.VerifyHashedPassword(user, user.PasswordHash, password) == PasswordVerificationResult.Failed;
        if (failed)
        {
            _log.Record(user?.Id, user?.FullName ?? "", LoginSecurity.FailedAction, "مستخدم", userName, "محاولة فاشلة");
            await _db.SaveChangesAsync();
            PrepareLogin(returnUrl);
            ViewData["Error"] = await IsLockedAsync(userName) ? LockedMessage : InvalidMessage;
            return View();
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user!.Id.ToString()),
            new(ClaimTypes.Name, user.FullName),
            new(ClaimTypes.Role, user.Role.ToString()),
            new("stamp", user.SecurityStamp),
            new("username", user.UserName)
        };
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme)));
        _log.Add(new ClaimsPrincipal(new ClaimsIdentity(claims)), "دخول", "مستخدم", user.UserName, "تسجيل دخول");
        await _db.SaveChangesAsync();
        if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)) return Redirect(returnUrl);
        return RedirectToAction("Index", "Home");
    }

    [HttpPost("/account/logout")]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync();
        return RedirectToAction(nameof(Login));
    }

    [AllowAnonymous]
    [HttpGet("/account/denied")]
    public IActionResult Denied() => View();

    private void PrepareLogin(string? returnUrl)
    {
        ViewData["ReturnUrl"] = returnUrl;
        ViewData["DemoMode"] = ShowDemoCredentials;
    }

    private async Task<bool> IsLockedAsync(string userName)
    {
        var since = Clock.Now.AddMinutes(-LockoutWindowMinutes);
        var failures = await _db.Activities.CountAsync(a =>
            a.Action == LoginSecurity.FailedAction && a.EntityId == userName && a.At >= since);
        return failures >= FailureLimit;
    }
}
