using System.Globalization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Rpms.Domain;
using Rpms.Infrastructure.Data;

namespace Rpms.Tests;

public class RpmsAppFactory : WebApplicationFactory<Program>
{
    public string DbPath { get; }
    private readonly string _environment;
    private readonly bool _demo;
    private readonly string? _apiKey;
    private readonly int _loginLimit;
    private readonly int _apiLimit;

    public RpmsAppFactory(string environment, bool demo, string? apiKey = null, int loginLimit = 20, int apiLimit = 120)
    {
        DbPath = Path.Combine(Path.GetTempPath(), "rpms-" + Guid.NewGuid().ToString("N") + ".db");
        _environment = environment;
        _demo = demo;
        _apiKey = apiKey;
        _loginLimit = loginLimit;
        _apiLimit = apiLimit;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(_environment);
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = "Sqlite",
                ["Database:ConnectionString"] = "Data Source=" + DbPath + ";Pooling=false",
                ["Security:EnableDemoMode"] = _demo ? "true" : "false",
                ["Security:ApiKey"] = _apiKey ?? "",
                ["Security:LoginRateLimit"] = _loginLimit.ToString(CultureInfo.InvariantCulture),
                ["Security:ApiRateLimit"] = _apiLimit.ToString(CultureInfo.InvariantCulture)
            });
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        foreach (var suffix in new[] { "", "-journal", "-wal", "-shm" })
        {
            try
            {
                var file = DbPath + suffix;
                if (File.Exists(file)) File.Delete(file);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}

public sealed class ProductionFactory : RpmsAppFactory
{
    public ProductionFactory() : base("Production", demo: false, apiKey: "prod-test-key") { }
}

public sealed class DevelopmentFactory : RpmsAppFactory
{
    public DevelopmentFactory() : base("Development", demo: false) { }
}

public sealed class DemoFlagFactory : RpmsAppFactory
{
    public DemoFlagFactory() : base("Production", demo: true) { }
}

public sealed class RateLimitFactory : RpmsAppFactory
{
    public RateLimitFactory() : base("Production", demo: false, loginLimit: 3, apiLimit: 3) { }
}

public sealed class ExistingUserFactory : RpmsAppFactory
{
    public const string KeptUser = "kept-user";
    public const string KeptHash = "kept-hash";
    public const string KeptStamp = "kept-stamp";
    public const string LegacyKey = "legacy-plaintext-key";

    public ExistingUserFactory() : base("Production", demo: false)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite("Data Source=" + DbPath + ";Pooling=false")
            .Options;
        using var db = new AppDbContext(options);
        db.Database.EnsureCreated();
        db.Users.Add(new AppUser
        {
            UserName = KeptUser,
            FullName = "Existing Operator",
            PasswordHash = KeptHash,
            SecurityStamp = KeptStamp,
            Role = AppRole.Admin,
            IsActive = true,
            CreatedAt = new DateTime(2024, 1, 1)
        });
        db.Settings.Add(new SettingEntry { Key = "api.key", Value = LegacyKey });
        db.SaveChanges();
    }
}
