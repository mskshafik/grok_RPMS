using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Rpms.Web.Data;

var builder = WebApplication.CreateBuilder(args);

var culture = (CultureInfo)CultureInfo.GetCultureInfo("ar-EG").Clone();
culture.NumberFormat = (NumberFormatInfo)CultureInfo.InvariantCulture.NumberFormat.Clone();
culture.DateTimeFormat = (DateTimeFormatInfo)CultureInfo.InvariantCulture.DateTimeFormat.Clone();
CultureInfo.DefaultThreadCurrentCulture = culture;
CultureInfo.DefaultThreadCurrentUICulture = culture;

builder.WebHost.ConfigureKestrel(options =>
{
    options.AddServerHeader = false;
});

var provider = builder.Configuration["Database:Provider"] ?? "Sqlite";
builder.Services.AddDbContext<AppDbContext>(options =>
{
    if (provider.Equals("SqlServer", StringComparison.OrdinalIgnoreCase))
    {
        var sql = builder.Configuration.GetConnectionString("SqlServer")
            ?? throw new InvalidOperationException("عيّن ConnectionStrings:SqlServer عند اختيار SqlServer.");
        options.UseSqlServer(sql, sqlOptions =>
        {
            // Azure SQL drops idle connections; retry transient faults without changing query results.
            sqlOptions.EnableRetryOnFailure(5, TimeSpan.FromSeconds(10), null);
        });
    }
    else
    {
        var sqlite = builder.Configuration["Database:ConnectionString"];
        if (string.IsNullOrWhiteSpace(sqlite))
            sqlite = "Data Source=" + Path.Combine(builder.Environment.ContentRootPath, "rpms.db");
        options.UseSqlite(sqlite);
    }
});

builder.Services.Configure<SecurityOptions>(builder.Configuration.GetSection(SecurityOptions.Section));
builder.Services.AddScoped<AppConfig>();
builder.Services.AddScoped<ActivityLog>();
builder.Services.AddScoped<ConditionService>();
builder.Services.AddScoped<WorkflowService>();
builder.Services.AddScoped<KpiService>();
builder.Services.AddScoped<ForecastService>();
builder.Services.AddScoped<AssistantService>();

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
});

builder.Services.AddHsts(options =>
{
    options.MaxAge = TimeSpan.FromDays(365);
    options.IncludeSubDomains = false;
    options.ExcludedHosts.Clear();
});

var cookieSecure = builder.Environment.IsDevelopment()
    ? CookieSecurePolicy.SameAsRequest
    : CookieSecurePolicy.Always;

builder.Services.AddAntiforgery(options =>
{
    options.Cookie.Name = "rpms.antiforgery";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = cookieSecure;
});

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/account/login";
        options.LogoutPath = "/account/logout";
        options.AccessDeniedPath = "/account/denied";
        options.Cookie.Name = "rpms.auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = cookieSecure;
        options.SlidingExpiration = true;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.Events.OnRedirectToLogin = context =>
        {
            if (context.Request.Path.StartsWithSegments("/api"))
                return WriteApiStatus(context, StatusCodes.Status401Unauthorized, "unauthorized");
            // A challenge that is already on the login path must not redirect to
            // itself. HEAD /account/login used to loop that way (302 forever).
            if (context.Request.Path.StartsWithSegments(context.Options.LoginPath))
            {
                context.Response.StatusCode = StatusCodes.Status200OK;
                return Task.CompletedTask;
            }
            context.Response.Redirect(context.RedirectUri);
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            if (context.Request.Path.StartsWithSegments("/api"))
                return WriteApiStatus(context, StatusCodes.Status403Forbidden, "forbidden");
            context.Response.Redirect(context.RedirectUri);
            return Task.CompletedTask;
        };
        options.Events.OnValidatePrincipal = async ctx =>
        {
            var stamp = ctx.Principal?.FindFirst("stamp")?.Value;
            var idRaw = ctx.Principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (!int.TryParse(idRaw, out var id)) { ctx.RejectPrincipal(); return; }
            var db = ctx.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
            var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id);
            if (user is null || !user.IsActive || user.SecurityStamp != stamp)
                ctx.RejectPrincipal();
        };
    });

builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
    options.AddPolicy("Admin", p => p.RequireRole(AppRole.Admin.ToString()));
    options.AddPolicy("Manage", p => p.RequireRole(AppRole.Admin.ToString(), AppRole.Manager.ToString()));
    options.AddPolicy("Engineer", p => p.RequireRole(AppRole.Admin.ToString(), AppRole.Manager.ToString(), AppRole.Engineer.ToString()));
    options.AddPolicy("Inspect", p => p.RequireRole(AppRole.Admin.ToString(), AppRole.Manager.ToString(), AppRole.Engineer.ToString(), AppRole.Inspector.ToString()));
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("login", httpContext =>
    {
        var limit = RateLimit(httpContext, "Security:LoginRateLimit", 20);
        return RateLimitPartition.GetFixedWindowLimiter(
            "login:" + ClientKey(httpContext),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = limit,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            });
    });
    options.AddPolicy("api", httpContext =>
    {
        var limit = RateLimit(httpContext, "Security:ApiRateLimit", 120);
        return RateLimitPartition.GetFixedWindowLimiter(
            "api:" + ClientKey(httpContext),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = limit,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            });
    });
    options.OnRejected = async (context, token) =>
    {
        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            var seconds = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds));
            context.HttpContext.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
        }
        if (context.HttpContext.Request.Path.StartsWithSegments("/api"))
        {
            context.HttpContext.Response.ContentType = "application/json; charset=utf-8";
            await context.HttpContext.Response.WriteAsync("{\"error\":\"too many requests\"}", token);
        }
    };
});

builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add(new Microsoft.AspNetCore.Mvc.AutoValidateAntiforgeryTokenAttribute());
});

var app = builder.Build();

app.UseForwardedHeaders();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Rpms.Security");
    // EF Core 8 creates the schema when the database is missing or empty, including
    // an Azure SQL database that was provisioned without tables.
    db.Database.EnsureCreated();
    var demoMode = app.Environment.IsDevelopment()
        || app.Configuration.GetValue("Security:EnableDemoMode", false);
    var hasUsers = db.Users.Any();
    if (!hasUsers && demoMode)
        DemoSeed.Run(db, enableDemoAccounts: true);
    else if (!hasUsers)
        logger.LogInformation("Demo accounts were not seeded. Set Security:EnableDemoMode only for a temporary demonstration.");
    if (ApiKeys.UpgradeStoredHash(db))
        logger.LogInformation("Stored API key was rewritten as a SHA-256 digest.");
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.Use(async (ctx, next) =>
{
    ctx.Response.OnStarting(() =>
    {
        ctx.Response.Headers.Remove("Server");
        ctx.Response.Headers.Remove("X-Powered-By");
        return Task.CompletedTask;
    });
    ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
    ctx.Response.Headers["X-Frame-Options"] = "DENY";
    ctx.Response.Headers["Permissions-Policy"] =
        "accelerometer=(), camera=(), geolocation=(), gyroscope=(), magnetometer=(), microphone=(self), payment=(), usb=()";
    // same-origin strips Referer on cross-origin tile requests. OSM's tile servers
    // answer that with the "403 Access blocked" image (x-blocked: No referer sent).
    ctx.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    ctx.Response.Headers["Content-Security-Policy"] =
        "default-src 'self'; " +
        "base-uri 'self'; " +
        "object-src 'none'; " +
        "frame-ancestors 'none'; " +
        "form-action 'self'; " +
        "img-src 'self' data: https://server.arcgisonline.com; " +
        "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; " +
        "font-src 'self' https://fonts.gstatic.com data:; " +
        "script-src 'self'; " +
        "connect-src 'self' https://server.arcgisonline.com;";
    await next();
});

app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapControllerRoute(name: "default", pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();

static string ClientKey(HttpContext httpContext) =>
    httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

static int RateLimit(HttpContext httpContext, string key, int fallback)
{
    var configured = httpContext.RequestServices.GetRequiredService<IConfiguration>().GetValue(key, fallback);
    return Math.Clamp(configured, 1, 10_000);
}

static Task WriteApiStatus(RedirectContext<CookieAuthenticationOptions> context, int status, string error)
{
    context.Response.StatusCode = status;
    context.Response.ContentType = "application/json; charset=utf-8";
    return context.Response.WriteAsync("{\"error\":\"" + error + "\"}");
}

public partial class Program { }
