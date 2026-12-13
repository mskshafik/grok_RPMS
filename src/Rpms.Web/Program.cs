using System.Globalization;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using Rpms.Infrastructure.Import;
using Rpms.Web.Data;

var builder = WebApplication.CreateBuilder(args);

var culture = (CultureInfo)CultureInfo.GetCultureInfo("ar-EG").Clone();
culture.NumberFormat = (NumberFormatInfo)CultureInfo.InvariantCulture.NumberFormat.Clone();
culture.DateTimeFormat = (DateTimeFormatInfo)CultureInfo.InvariantCulture.DateTimeFormat.Clone();
CultureInfo.DefaultThreadCurrentCulture = culture;
CultureInfo.DefaultThreadCurrentUICulture = culture;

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
            sqlOptions.CommandTimeout(120);
            // Wide element rows stay under SQL Server's 2100-parameter batch limit.
            sqlOptions.MaxBatchSize(40);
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

builder.Services.AddMemoryCache();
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

builder.Services.AddAntiforgery(options =>
{
    options.Cookie.Name = "rpms.antiforgery";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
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
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.SlidingExpiration = true;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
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

builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add(new Microsoft.AspNetCore.Mvc.AutoValidateAntiforgeryTokenAttribute());
});

var app = builder.Build();

app.UseForwardedHeaders();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    // EF Core 8 creates the schema when the database is missing or empty, including
    // an Azure SQL database that was provisioned without tables.
    db.Database.EnsureCreated();
    // Existing SQLite files and Azure SQL already have rows. EnsureCreated will not
    // add GeoJson to them; add the column before the catalog write.
    GeometrySchema.EnsureColumn(db);
    PerformanceSchema.EnsureIndexes(db);
    ReferenceSeed.Ensure(db);
    // replaceExisting stays false: a stamp change must not wipe work orders, inspections, or complaints.
    var imported = DroobImporter.Apply(db);
    // Synthetic shapes are only for a database that never received a network.
    // A populated database with a stale stamp is left alone, including blank GeoJson.
    if (!DroobImporter.IsCurrent(db) && !imported.PreservedOperationalData)
        GeometrySchema.Backfill(db);
    if (imported.PreservedOperationalData)
    {
        app.Logger.LogWarning(
            "Droob catalog stamp {Stamp} is not current, but Elements already has rows. Work orders, inspections, complaints, and the network were left unchanged. A full replace runs only when DroobImporter.Apply is called with replaceExisting: true.",
            DroobImporter.StampValue);
    }
    if (imported.Imported)
    {
        app.Logger.LogInformation(
            "Droob catalog: {Elements} elements ({Regions} region boundaries, {Streets} street centerlines), {Municipalities} municipalities, {Districts} districts, {Sectors} sectors, {Contracts} contracts, {PlanItems} plan items. GIS key: NetworkElement.{GisKey}. Source CRS {Source} -> {Target}.",
            imported.Elements, imported.RegionBoundaries, imported.StreetCenterlines, imported.Municipalities, imported.Districts, imported.Sectors, imported.Contracts, imported.PlanItems, DroobImporter.GisKey, DroobBoundaries.SourceCrs, DroobBoundaries.TargetCrs);
    }
}

if (!app.Environment.IsDevelopment())
    app.UseExceptionHandler("/Home/Error");

app.Use(async (ctx, next) =>
{
    ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
    ctx.Response.Headers["X-Frame-Options"] = "DENY";
    // same-origin strips Referer on cross-origin tile requests. OSM's tile servers
    // answer that with the "403 Access blocked" image (x-blocked: No referer sent).
    ctx.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    ctx.Response.Headers["Content-Security-Policy"] =
        "default-src 'self'; img-src 'self' data: https://server.arcgisonline.com; " +
        "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; font-src 'self' https://fonts.gstatic.com data:; " +
        "script-src 'self' 'unsafe-inline'; connect-src 'self' https://server.arcgisonline.com;";
    await next();
});

app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapControllerRoute(name: "default", pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
