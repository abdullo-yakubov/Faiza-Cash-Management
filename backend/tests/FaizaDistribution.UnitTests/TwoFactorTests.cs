using System.Text;
using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using FaizaDistribution.Infrastructure;
using FaizaDistribution.Infrastructure.Services;
using Microsoft.AspNetCore.DataProtection;
using Xunit;

public class TwoFactorTests
{
    private static readonly byte[] Secret = Encoding.ASCII.GetBytes("12345678901234567890");

    // Контрольные значения RFC 6238, последние шесть цифр.
    [Theory]
    [InlineData(59, "287082")]
    [InlineData(1111111109, "081804")]
    [InlineData(1234567890, "005924")]
    [InlineData(20000000000, "353130")]
    public void Codes_match_rfc6238(long time, string expected) => Assert.Equal(expected, Totp.Code(Secret, time / 30));

    [Fact]
    public void Code_is_accepted_once_and_expires()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1234567890);
        var step = Totp.Match(Secret, "005924", 0, now);
        Assert.NotNull(step);
        Assert.Null(Totp.Match(Secret, "005924", step!.Value, now));
        Assert.Null(Totp.Match(Secret, "005924", 0, now.AddMinutes(2)));
    }

    [Fact]
    public void Base32_matches_known_secret() => Assert.Equal("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ", Totp.Base32(Secret));

    [Fact]
    public void Recovery_code_works_once()
    {
        var service = new TwoFactor(new EphemeralDataProtectionProvider());
        var user = new User();
        service.Begin(user);
        var codes = TwoFactor.Enable(user);
        Assert.True(service.Consume(user, codes[0].ToLowerInvariant()));
        Assert.False(service.Consume(user, codes[0]));
        Assert.Equal(7, user.RecoveryCodes.Length);
    }

    [Theory]
    [InlineData("Host=db;Database=faiza_cash")]
    [InlineData("Host=other;Database=another")]
    [InlineData("")]
    public void Restore_refuses_unsafe_target(string target) =>
        Assert.Throws<BusinessException>(() => BackupService.RestoreTarget(target, "Host=db;Database=faiza_cash"));

    [Fact]
    public void Restore_accepts_separate_database() =>
        Assert.Equal("faiza_cash_restore", BackupService.RestoreTarget("Host=db;Database=faiza_cash_restore", "Host=db;Database=faiza_cash").Database);
}
