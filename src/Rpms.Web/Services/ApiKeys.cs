using System.Security.Cryptography;
using System.Text;

namespace Rpms.Web.Services;

/// <summary>
/// API keys are never stored or compared as plaintext. Incoming keys are hashed
/// with SHA-256 and compared to the stored digest with a fixed-time check.
/// </summary>
public static class ApiKeys
{
    public const string SettingKey = "api.key";
    public const string Prefix = "sha256:";

    public static string Hash(string key)
    {
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        return Prefix + Convert.ToHexString(digest).ToLowerInvariant();
    }

    public static bool IsHashed(string? value) =>
        !string.IsNullOrEmpty(value) && value.StartsWith(Prefix, StringComparison.Ordinal);

    public static bool MatchesConfigured(string? provided, string? configured)
    {
        if (string.IsNullOrEmpty(provided) || string.IsNullOrEmpty(configured)) return false;
        var actual = SHA256.HashData(Encoding.UTF8.GetBytes(provided));
        var expected = SHA256.HashData(Encoding.UTF8.GetBytes(configured));
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }

    public static bool MatchesStored(string? provided, string? stored)
    {
        if (string.IsNullOrEmpty(provided) || string.IsNullOrEmpty(stored)) return false;
        var actual = SHA256.HashData(Encoding.UTF8.GetBytes(provided));
        byte[] expected;
        if (IsHashed(stored))
        {
            if (!TryDecode(stored.AsSpan(Prefix.Length), out expected)) return false;
        }
        else
        {
            expected = SHA256.HashData(Encoding.UTF8.GetBytes(stored));
        }
        if (expected.Length != actual.Length) return false;
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }

    /// <summary>
    /// Rewrites a legacy plaintext <c>api.key</c> setting as a SHA-256 digest.
    /// User rows are not loaded or updated.
    /// </summary>
    public static bool UpgradeStoredHash(AppDbContext db)
    {
        var row = db.Settings.FirstOrDefault(s => s.Key == SettingKey);
        if (row is null || string.IsNullOrWhiteSpace(row.Value) || IsHashed(row.Value)) return false;
        row.Value = Hash(row.Value);
        db.SaveChanges();
        return true;
    }

    private static bool TryDecode(ReadOnlySpan<char> hex, out byte[] bytes)
    {
        try
        {
            bytes = Convert.FromHexString(hex);
            return true;
        }
        catch (FormatException)
        {
            bytes = Array.Empty<byte>();
            return false;
        }
    }
}

public static class ApiPaging
{
    public const int DefaultSize = 50;
    public const int MaxSize = 200;
    public const int MaxPage = 100_000;

    public static (int Page, int Size) Normalize(int page, int pageSize)
    {
        var size = pageSize < 1 ? DefaultSize : Math.Min(pageSize, MaxSize);
        var p = page < 1 ? 1 : Math.Min(page, MaxPage);
        return (p, size);
    }
}

public static class LoginSecurity
{
    public const string FailedAction = "فشل دخول";
    public const int DefaultFailures = 5;
    public const int DefaultMinutes = 15;
}

public sealed class SecurityOptions
{
    public const string Section = "Security";
    public bool EnableDemoMode { get; set; }
    public string ApiKey { get; set; } = "";
    public int LoginRateLimit { get; set; } = 20;
    public int ApiRateLimit { get; set; } = 120;
    public int LockoutFailures { get; set; } = LoginSecurity.DefaultFailures;
    public int LockoutMinutes { get; set; } = LoginSecurity.DefaultMinutes;
}
