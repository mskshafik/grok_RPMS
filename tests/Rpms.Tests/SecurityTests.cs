using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Rpms.Domain;
using Rpms.Infrastructure.Data;
using Rpms.Web.Services;
using Xunit;

namespace Rpms.Tests;

public class ApiKeySecurityTests
{
    [Fact]
    public void Hash_is_sha256_and_not_the_plaintext()
    {
        var hash = ApiKeys.Hash("rpms-demo-key-2026");
        Assert.StartsWith("sha256:", hash);
        Assert.Equal(7 + 64, hash.Length);
        Assert.DoesNotContain("rpms-demo-key-2026", hash);
        Assert.Matches("^sha256:[0-9a-f]{64}$", hash);
    }

    [Fact]
    public void Matches_configured_and_stored_keys_with_equal_length_digests()
    {
        Assert.True(ApiKeys.MatchesConfigured("prod-test-key", "prod-test-key"));
        Assert.False(ApiKeys.MatchesConfigured("prod-test-key", "other-test-key"));
        Assert.False(ApiKeys.MatchesConfigured("prod-test-key", ""));
        Assert.False(ApiKeys.MatchesConfigured("", "prod-test-key"));
        Assert.False(ApiKeys.MatchesConfigured(null, "prod-test-key"));

        var stored = ApiKeys.Hash("rpms-demo-key-2026");
        Assert.True(ApiKeys.MatchesStored("rpms-demo-key-2026", stored));
        Assert.False(ApiKeys.MatchesStored("rpms-demo-key-2026-nope", stored));
        Assert.False(ApiKeys.MatchesStored("x", stored));
        Assert.True(ApiKeys.MatchesStored("legacy-plaintext-key", "legacy-plaintext-key"));
        Assert.False(ApiKeys.MatchesStored("legacy-plaintext-key", "sha256:ab"));
        Assert.False(ApiKeys.MatchesStored("legacy-plaintext-key", "sha256:zz"));
        Assert.False(ApiKeys.MatchesStored("legacy-plaintext-key", "sha256:" + new string('a', 64)));
    }

    [Fact]
    public void Paging_defaults_to_50_and_caps_at_200()
    {
        Assert.Equal((1, 50), ApiPaging.Normalize(0, 0));
        Assert.Equal((1, 50), ApiPaging.Normalize(-3, -10));
        Assert.Equal((2, 50), ApiPaging.Normalize(2, 50));
        Assert.Equal((4, 200), ApiPaging.Normalize(4, 9999));
        Assert.Equal((ApiPaging.MaxPage, 200), ApiPaging.Normalize(int.MaxValue, int.MaxValue));
    }

    [Fact]
    public void Upgrade_hashes_plaintext_key_and_leaves_users_alone()
    {
        var path = Path.Combine(Path.GetTempPath(), "rpms-unit-" + Guid.NewGuid().ToString("N") + ".db");
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite("Data Source=" + path + ";Pooling=false")
            .Options;
        try
        {
            using (var db = new AppDbContext(options))
            {
                db.Database.EnsureCreated();
                db.Users.Add(new AppUser
                {
                    UserName = "kept-user",
                    FullName = "Existing",
                    PasswordHash = "kept-hash",
                    SecurityStamp = "kept-stamp",
                    Role = AppRole.Viewer,
                    IsActive = true,
                    CreatedAt = new DateTime(2024, 1, 1)
                });
                db.Settings.Add(new SettingEntry { Key = "api.key", Value = "legacy-plaintext-key" });
                db.SaveChanges();
                Assert.True(ApiKeys.UpgradeStoredHash(db));
            }

            using (var db = new AppDbContext(options))
            {
                var user = Assert.Single(db.Users);
                Assert.Equal("kept-user", user.UserName);
                Assert.Equal("kept-hash", user.PasswordHash);
                Assert.Equal("kept-stamp", user.SecurityStamp);
                var stored = db.Settings.Single(s => s.Key == "api.key").Value;
                Assert.StartsWith("sha256:", stored);
                Assert.DoesNotContain("legacy-plaintext-key", stored);
                Assert.True(ApiKeys.MatchesStored("legacy-plaintext-key", stored));
                Assert.False(ApiKeys.MatchesStored("other-key", stored));
                Assert.False(ApiKeys.UpgradeStoredHash(db));
            }
        }
        finally
        {
            try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { }
        }
    }

    [Fact]
    public void Client_script_and_views_do_not_inject_html()
    {
        var root = RepoRoot();
        var js = File.ReadAllText(Path.Combine(root, "src", "Rpms.Web", "wwwroot", "js", "site.js"));
        Assert.DoesNotContain("innerHTML", js);
        Assert.Contains("textContent", js);
        Assert.Contains("createElement", js);

        var views = Directory.GetFiles(Path.Combine(root, "src", "Rpms.Web", "Views"), "*.cshtml", SearchOption.AllDirectories);
        Assert.NotEmpty(views);
        foreach (var view in views)
        {
            var html = File.ReadAllText(view);
            Assert.DoesNotContain("onclick=", html, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("onchange=", html, StringComparison.OrdinalIgnoreCase);
            foreach (Match script in Regex.Matches(html, "<script\\b([^>]*)>", RegexOptions.IgnoreCase))
            {
                var attrs = script.Groups[1].Value;
                var external = attrs.Contains("src=", StringComparison.OrdinalIgnoreCase);
                var json = attrs.Contains("application/json", StringComparison.OrdinalIgnoreCase);
                Assert.True(external || json, Path.GetFileName(view) + " has an inline script");
            }
        }
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Rpms.sln"))) return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Rpms.sln");
    }
}

public class ProductionSecurityTests : IClassFixture<ProductionFactory>
{
    private readonly ProductionFactory _factory;
    public ProductionSecurityTests(ProductionFactory factory) => _factory = factory;

    [Fact]
    public async Task Headers_hsts_csp_and_permissions_are_set_and_server_is_hidden()
    {
        using var client = SecurityHttp.Create(_factory);
        var response = await client.GetAsync("/account/login");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var hsts = Assert.Single(response.Headers.GetValues("Strict-Transport-Security"));
        Assert.Contains("max-age=", hsts, StringComparison.OrdinalIgnoreCase);

        var csp = Assert.Single(response.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains("frame-ancestors 'none'", csp);
        Assert.Contains("base-uri 'self'", csp);
        Assert.Contains("object-src 'none'", csp);
        Assert.Contains("form-action 'self'", csp);
        Assert.Contains("https://server.arcgisonline.com", csp);
        Assert.Contains("https://fonts.googleapis.com", csp);
        Assert.Contains("https://fonts.gstatic.com", csp);
        var scriptSrc = csp.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Single(part => part.StartsWith("script-src ", StringComparison.Ordinal));
        Assert.DoesNotContain("unsafe-inline", scriptSrc);
        Assert.Contains("'self'", scriptSrc);

        var policy = Assert.Single(response.Headers.GetValues("Permissions-Policy"));
        Assert.Contains("camera=()", policy);
        Assert.Contains("microphone=(self)", policy);

        Assert.False(response.Headers.Contains("Server"));

        var kestrel = _factory.Services.GetRequiredService<IOptions<Microsoft.AspNetCore.Server.Kestrel.Core.KestrelServerOptions>>().Value;
        Assert.False(kestrel.AddServerHeader);

        var auth = _factory.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(CookieAuthenticationDefaults.AuthenticationScheme);
        Assert.Equal(CookieSecurePolicy.Always, auth.Cookie.SecurePolicy);
        Assert.Equal("rpms.auth", auth.Cookie.Name);
        Assert.True(auth.Cookie.HttpOnly);

        var antiforgery = _factory.Services.GetRequiredService<IOptions<AntiforgeryOptions>>().Value;
        Assert.Equal(CookieSecurePolicy.Always, antiforgery.Cookie.SecurePolicy);
        Assert.Equal("rpms.antiforgery", antiforgery.Cookie.Name);
        Assert.True(antiforgery.Cookie.HttpOnly);

        Assert.True(response.Headers.TryGetValues("Set-Cookie", out var cookies));
        var cookieText = string.Join("\n", cookies);
        Assert.Contains("rpms.antiforgery", cookieText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookieText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Head_login_is_not_a_redirect_loop()
    {
        using var client = SecurityHttp.Create(_factory);
        var response = await client.SendAsync(new HttpRequestMessage(HttpMethod.Head, "/account/login"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null(response.Headers.Location);
    }

    [Fact]
    public async Task Demo_credentials_are_hidden()
    {
        using var client = SecurityHttp.Create(_factory);
        var html = await (await client.GetAsync("/account/login")).Content.ReadAsStringAsync();
        Assert.DoesNotContain("حسابات التجربة", html);
        Assert.DoesNotContain("Admin@123", html);
        Assert.DoesNotContain("data-pass", html);
        Assert.Contains("name=\"password\"", html);
    }

    [Fact]
    public async Task Api_without_a_key_is_401_json_not_a_login_redirect()
    {
        using var client = SecurityHttp.Create(_factory);
        foreach (var path in new[] { "/api/v1/elements", "/api/v1/complaints", "/api/v1/workorders" })
        {
            var response = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Null(response.Headers.Location);
            Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
            var body = await response.Content.ReadAsStringAsync();
            Assert.Contains("unauthorized", body);
            Assert.DoesNotContain("/account/login", body);
        }

        var health = await client.GetAsync("/api/v1/health");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
    }

    [Fact]
    public async Task Api_key_is_checked_and_pages_are_capped()
    {
        using var client = SecurityHttp.Create(_factory);
        var missing = await client.GetAsync("/api/v1/elements");
        Assert.Equal(HttpStatusCode.Unauthorized, missing.StatusCode);

        using var wrong = new HttpRequestMessage(HttpMethod.Get, "/api/v1/elements?pageSize=9999");
        wrong.Headers.Add("X-Api-Key", "not-the-key");
        var rejected = await client.SendAsync(wrong);
        Assert.Equal(HttpStatusCode.Unauthorized, rejected.StatusCode);

        using var ok = new HttpRequestMessage(HttpMethod.Get, "/api/v1/elements?page=0&pageSize=9999");
        ok.Headers.Add("X-Api-Key", "prod-test-key");
        var response = await client.SendAsync(ok);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("200", Assert.Single(response.Headers.GetValues("X-Page-Size")));
        Assert.Equal("1", Assert.Single(response.Headers.GetValues("X-Page")));
        var json = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(json);
        Assert.Equal(JsonValueKind.Array, document.RootElement.ValueKind);
        Assert.True(document.RootElement.GetArrayLength() <= 200);

        using var complaints = new HttpRequestMessage(HttpMethod.Get, "/api/v1/complaints");
        complaints.Headers.Add("X-Api-Key", "prod-test-key");
        var complaintsResponse = await client.SendAsync(complaints);
        Assert.Equal(HttpStatusCode.OK, complaintsResponse.StatusCode);
        Assert.Equal("50", Assert.Single(complaintsResponse.Headers.GetValues("X-Page-Size")));

        using var orders = new HttpRequestMessage(HttpMethod.Get, "/api/v1/workorders?pageSize=5000");
        orders.Headers.Add("X-Api-Key", "prod-test-key");
        var ordersResponse = await client.SendAsync(orders);
        Assert.Equal(HttpStatusCode.OK, ordersResponse.StatusCode);
        Assert.Equal("200", Assert.Single(ordersResponse.Headers.GetValues("X-Page-Size")));
    }
}

public class DevelopmentSecurityTests : IClassFixture<DevelopmentFactory>
{
    private readonly DevelopmentFactory _factory;
    public DevelopmentSecurityTests(DevelopmentFactory factory) => _factory = factory;

    [Fact]
    public async Task Demo_credentials_are_visible_and_cookies_follow_the_request()
    {
        var auth = _factory.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(CookieAuthenticationDefaults.AuthenticationScheme);
        Assert.Equal(CookieSecurePolicy.SameAsRequest, auth.Cookie.SecurePolicy);
        var antiforgery = _factory.Services.GetRequiredService<IOptions<AntiforgeryOptions>>().Value;
        Assert.Equal(CookieSecurePolicy.SameAsRequest, antiforgery.Cookie.SecurePolicy);

        using var client = SecurityHttp.Create(_factory);
        var html = await (await client.GetAsync("/account/login")).Content.ReadAsStringAsync();
        Assert.Contains("حسابات التجربة", html);
        Assert.Contains("Admin@123", html);
        Assert.Contains("data-pass=\"Admin@123\"", html);

        var head = await client.SendAsync(new HttpRequestMessage(HttpMethod.Head, "/account/login"));
        Assert.Equal(HttpStatusCode.OK, head.StatusCode);
    }

    [Fact]
    public async Task Stored_demo_key_works_and_settings_never_render_it()
    {
        using var client = SecurityHttp.Create(_factory);
        var login = await SecurityHttp.PostLogin(client, "admin", "Admin@123");
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);

        var settings = await client.GetAsync("/Settings");
        Assert.Equal(HttpStatusCode.OK, settings.StatusCode);
        var html = await settings.Content.ReadAsStringAsync();
        Assert.DoesNotContain("rpms-demo-key-2026", html);
        Assert.Contains("SHA-256", html);
        Assert.Contains("type=\"password\"", html);
        Assert.DoesNotContain("value=\"sha256:", html);

        var map = await client.GetAsync("/Map");
        Assert.Equal(HttpStatusCode.OK, map.StatusCode);
        var mapHtml = await map.Content.ReadAsStringAsync();
        Assert.Contains("map-boot.js", mapHtml);
        Assert.Contains("leaflet.js", mapHtml);
        Assert.DoesNotContain("onchange=", mapHtml);
        Assert.DoesNotContain("onclick=", mapHtml);

        var kpis = await client.GetAsync("/api/v1/kpis");
        Assert.Equal(HttpStatusCode.OK, kpis.StatusCode);

        using var anonymous = SecurityHttp.Create(_factory);
        using var withKey = new HttpRequestMessage(HttpMethod.Get, "/api/v1/elements?pageSize=10");
        withKey.Headers.Add("X-Api-Key", "rpms-demo-key-2026");
        var keyed = await anonymous.SendAsync(withKey);
        Assert.Equal(HttpStatusCode.OK, keyed.StatusCode);
        Assert.Equal("10", Assert.Single(keyed.Headers.GetValues("X-Page-Size")));

        using var badKey = new HttpRequestMessage(HttpMethod.Get, "/api/v1/elements");
        badKey.Headers.Add("X-Api-Key", "rpms-demo-key-2026-nope");
        var denied = await anonymous.SendAsync(badKey);
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
    }

    [Fact]
    public async Task Repeated_failures_lock_the_account_and_do_not_log_the_password()
    {
        using var client = SecurityHttp.Create(_factory);
        string? token = null;
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var response = await SecurityHttp.PostLogin(client, "viewer", "WrongPassword!9", token);
            var html = await response.Content.ReadAsStringAsync();
            token = SecurityHttp.Token(html);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.DoesNotContain("WrongPassword!9", html);
        }

        var locked = await SecurityHttp.PostLogin(client, "viewer", "Viewer@123", token);
        var lockedHtml = System.Net.WebUtility.HtmlDecode(await locked.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, locked.StatusCode);
        Assert.Contains("مؤقتاً", lockedHtml);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var logs = await db.Activities.AsNoTracking()
            .Where(a => a.Action == LoginSecurity.FailedAction && a.EntityId == "viewer")
            .ToListAsync();
        Assert.Equal(5, logs.Count);
        Assert.All(logs, entry =>
        {
            Assert.Equal("محاولة فاشلة", entry.Details);
            Assert.DoesNotContain("WrongPassword", entry.Details);
            Assert.DoesNotContain("Viewer@123", entry.Details);
            Assert.DoesNotContain("Viewer@123", entry.EntityId);
        });
    }
}

public class DemoFlagSecurityTests : IClassFixture<DemoFlagFactory>
{
    private readonly DemoFlagFactory _factory;
    public DemoFlagSecurityTests(DemoFlagFactory factory) => _factory = factory;

    [Fact]
    public async Task Production_with_the_flag_shows_demo_credentials()
    {
        using var client = SecurityHttp.Create(_factory);
        var html = await (await client.GetAsync("/account/login")).Content.ReadAsStringAsync();
        Assert.Contains("حسابات التجربة", html);
        Assert.Contains("Admin@123", html);
        var login = await SecurityHttp.PostLogin(client, "admin", "Admin@123");
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
    }
}

public class RateLimitSecurityTests : IClassFixture<RateLimitFactory>
{
    private readonly RateLimitFactory _factory;
    public RateLimitSecurityTests(RateLimitFactory factory) => _factory = factory;

    [Fact]
    public async Task Login_and_api_are_rate_limited()
    {
        using var client = SecurityHttp.Create(_factory);
        var login = new List<HttpStatusCode>();
        for (var i = 0; i < 4; i++)
        {
            var response = await client.PostAsync("/account/login", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["userName"] = "admin",
                ["password"] = "x"
            }));
            login.Add(response.StatusCode);
        }
        Assert.All(login.Take(3), status => Assert.NotEqual(HttpStatusCode.TooManyRequests, status));
        Assert.Equal(HttpStatusCode.TooManyRequests, login[^1]);

        var api = new List<HttpStatusCode>();
        string? limitedBody = null;
        for (var i = 0; i < 4; i++)
        {
            var response = await client.GetAsync("/api/v1/elements");
            api.Add(response.StatusCode);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                limitedBody = await response.Content.ReadAsStringAsync();
        }
        Assert.Equal(HttpStatusCode.Unauthorized, api[0]);
        Assert.Equal(HttpStatusCode.TooManyRequests, api[^1]);
        Assert.Contains("too many requests", limitedBody);
    }
}

public class ExistingUserSecurityTests : IClassFixture<ExistingUserFactory>
{
    private readonly ExistingUserFactory _factory;
    public ExistingUserSecurityTests(ExistingUserFactory factory) => _factory = factory;

    [Fact]
    public async Task Startup_keeps_existing_users_and_hashes_the_legacy_api_key()
    {
        using var client = SecurityHttp.Create(_factory);
        var html = await (await client.GetAsync("/account/login")).Content.ReadAsStringAsync();
        Assert.DoesNotContain("Admin@123", html);
        Assert.DoesNotContain("حسابات التجربة", html);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Contains(_factory.DbPath, db.Database.GetDbConnection().ConnectionString);
        var user = Assert.Single(await db.Users.AsNoTracking().ToListAsync());
        Assert.Equal(ExistingUserFactory.KeptUser, user.UserName);
        Assert.Equal(ExistingUserFactory.KeptHash, user.PasswordHash);
        Assert.Equal(ExistingUserFactory.KeptStamp, user.SecurityStamp);
        Assert.DoesNotContain(await db.Users.Select(u => u.UserName).ToListAsync(), name => name == "admin");

        var stored = await db.Settings.AsNoTracking().SingleAsync(s => s.Key == "api.key");
        Assert.StartsWith("sha256:", stored.Value);
        Assert.DoesNotContain(ExistingUserFactory.LegacyKey, stored.Value);
        Assert.True(ApiKeys.MatchesStored(ExistingUserFactory.LegacyKey, stored.Value));

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/workorders?pageSize=10");
        request.Headers.Add("X-Api-Key", ExistingUserFactory.LegacyKey);
        var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}

internal static class SecurityHttp
{
    public static HttpClient Create(WebApplicationFactory<Program> factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost")
        });

    public static async Task<HttpResponseMessage> PostLogin(HttpClient client, string user, string password, string? token = null)
    {
        if (string.IsNullOrEmpty(token))
        {
            var page = await client.GetAsync("/account/login");
            token = Token(await page.Content.ReadAsStringAsync());
        }
        Assert.False(string.IsNullOrEmpty(token));
        var form = new Dictionary<string, string>
        {
            ["userName"] = user,
            ["password"] = password,
            ["__RequestVerificationToken"] = token!
        };
        return await client.PostAsync("/account/login", new FormUrlEncodedContent(form));
    }

    public static string Token(string html)
    {
        var match = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
        if (!match.Success)
            match = Regex.Match(html, "value=\"([^\"]+)\"[^>]*name=\"__RequestVerificationToken\"");
        return match.Success ? match.Groups[1].Value : "";
    }
}
