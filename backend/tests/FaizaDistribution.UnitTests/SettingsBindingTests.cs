using FaizaDistribution.Infrastructure.Settings;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace FaizaDistribution.UnitTests;

/// <summary>
/// Typed settings must behave like the former <c>configuration[key] ?? default</c> reads:
/// a missing key or an explicit null keeps the default value.
/// </summary>
public sealed class SettingsBindingTests
{
    private static T Bind<T>(string section, params string[] keys) where T : new() =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(keys.ToDictionary(key => $"{section}:{key}", _ => (string?)null))
            .Build()
            .GetSection(section)
            .Get<T>() ?? new T();

    [Fact]
    public void NullValuesKeepSecurityDefaults()
    {
        var settings = Bind<SecuritySettings>(SecuritySettings.SectionName,
            "RequireTwoFactor", "SeparateAdminDuties", "AllowAdminPasswordSet", "TwoFactorRoles");

        Assert.False(settings.RequireTwoFactor);
        Assert.False(settings.SeparateAdminDuties);
        Assert.True(settings.AdminCanSetPassword);
        Assert.Equal(SecuritySettings.AllRoles, settings.TwoFactorRoles);
    }

    [Fact]
    public void NullValuesKeepJwtAndCookieDefaults()
    {
        var jwt = Bind<JwtSettings>(JwtSettings.SectionName, "Key", "Issuer", "Audience");
        var cookie = Bind<RefreshCookieSettings>(RefreshCookieSettings.SectionName, "Secure", "SameSite");

        Assert.Null(jwt.Key);
        Assert.Equal("FaizaCash", jwt.Issuer);
        Assert.Equal("FaizaCash", jwt.Audience);
        Assert.Null(cookie.Secure);
        Assert.Equal("Strict", cookie.SameSite);
    }

    [Fact]
    public void NullValuesKeepBackupDefaults()
    {
        var settings = Bind<BackupSettings>(BackupSettings.SectionName, "IntervalHours", "RetentionDays", "Directory");

        Assert.Equal(0, settings.IntervalHours);
        Assert.Null(settings.RetentionDays);
        Assert.Null(settings.Directory);
    }
}
