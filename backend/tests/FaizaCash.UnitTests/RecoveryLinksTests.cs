using FaizaDistribution.Infrastructure;
using Microsoft.AspNetCore.DataProtection;
using Xunit;

namespace FaizaDistribution.UnitTests;

public sealed class RecoveryLinksTests
{
    private readonly EphemeralDataProtectionProvider keys = new();

    [Fact]
    public void LinkIdentifiesOnlyThePasswordVersionAtIssue()
    {
        var links = new RecoveryLinks(keys);
        var id = Guid.NewGuid();
        var result = links.Read(links.Issue(id, "old salted hash"));
        Assert.Equal(id, result?.UserId);
        Assert.Equal(Tokens.Hash("old salted hash"), result?.PasswordStamp);
        Assert.NotEqual(Tokens.Hash("replacement salted hash"), result?.PasswordStamp);
    }

    [Fact]
    public void RejectsExpiredMalformedAndForeignLinks()
    {
        var links = new RecoveryLinks(keys);
        var protector = keys.CreateProtector("FaizaCash.EmailPasswordRecovery.v1").ToTimeLimitedDataProtector();
        var payload = $"{Guid.NewGuid()}|stamp";
        Assert.Null(links.Read(protector.Protect(payload, DateTimeOffset.UtcNow.AddMinutes(-1))));
        Assert.Null(links.Read("not-a-link"));
        Assert.Null(links.Read(new string('X', 2049)));
        Assert.Null(links.Read(keys.CreateProtector("OtherPurpose").Protect(payload)));
    }
}
