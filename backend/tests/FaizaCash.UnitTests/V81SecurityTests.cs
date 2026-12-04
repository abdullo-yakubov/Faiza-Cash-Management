using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using FaizaDistribution.Infrastructure;
using FaizaDistribution.Infrastructure.Settings;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace FaizaDistribution.UnitTests;

public sealed class ApprovalRulesTests
{
    [Theory]
    [InlineData(null, "expense", "5000.00", false, false)]
    [InlineData("1000.00", "expense", "999.99", false, false)]
    [InlineData("1000.00", "expense", "1000.00", false, true)]
    [InlineData("1000.00", "income", "5000.00", false, false)]
    [InlineData("1000.00", "expense", "5000.00", true, false)]
    public void ThresholdAppliesToOrdinaryExpensesOnly(string? threshold, string type, string amount, bool reversal, bool expected) =>
        Assert.Equal(expected, ApprovalRules.Required(threshold is null ? null : decimal.Parse(threshold, System.Globalization.CultureInfo.InvariantCulture), type,
            decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), reversal, null));

    [Fact]
    public void TransferSidesAreNotSubjectToThreshold() => Assert.False(ApprovalRules.Required(1m, "expense", 10m, false, 5));

    [Theory]
    [InlineData("draft", false, true)]
    [InlineData("draft", true, false)]
    [InlineData("pending_approval", true, false)]
    [InlineData("rejected", true, false)]
    [InlineData("approved", true, true)]
    [InlineData("posted", false, false)]
    public void OnlyApprovedOrUnrestrictedDraftsPost(string status, bool required, bool expected) => Assert.Equal(expected, ApprovalRules.CanPost(status, required));

    [Fact]
    public void AuthorCannotApproveOwnDocument()
    {
        var author = Guid.NewGuid();
        Assert.False(ApprovalRules.CanDecide(author, author));
        Assert.True(ApprovalRules.CanDecide(author, Guid.NewGuid()));
        Assert.True(ApprovalRules.Editable("rejected"));
        Assert.False(ApprovalRules.Editable("approved"));
    }
}

public sealed class RecoveryLinkLifetimeTests
{
    private sealed class Clock(DateTimeOffset now) : TimeProvider { public DateTimeOffset Now { get; set; } = now; public override DateTimeOffset GetUtcNow() => Now; }

    [Fact]
    public void ExpiredLinkIsReportedSeparatelyFromInvalidOne()
    {
        var keys = new EphemeralDataProtectionProvider();
        var clock = new Clock(DateTimeOffset.UtcNow);
        var links = new RecoveryLinks(keys, clock);
        var token = links.Issue(Guid.NewGuid(), "hash", TimeSpan.FromMinutes(15));
        Assert.Equal(RecoveryLinkState.Valid, links.Inspect(token).State);
        clock.Now = clock.Now.AddMinutes(16);
        Assert.Equal(RecoveryLinkState.Expired, links.Inspect(token).State);
        Assert.Null(links.Read(token));
        Assert.Equal(RecoveryLinkState.Invalid, links.Inspect(token[..^2] + "AA").State);
    }

    [Fact]
    public void AdministratorLinkLivesLongerThanEmailLink()
    {
        var clock = new Clock(DateTimeOffset.UtcNow);
        var links = new RecoveryLinks(new EphemeralDataProtectionProvider(), clock);
        var email = links.Issue(Guid.NewGuid(), "hash");
        var admin = links.Issue(Guid.NewGuid(), "hash", RecoveryLinks.AdminLifetime);
        clock.Now = clock.Now.AddHours(2);
        Assert.Equal(RecoveryLinkState.Expired, links.Inspect(email).State);
        Assert.Equal(RecoveryLinkState.Valid, links.Inspect(admin).State);
    }
}

public sealed class AuditChainTests
{
    private static AuditEvent Event(long id, string details = "{}") => new()
    {
        Id = id, Action = "operation_posted", Entity = "operation", EntityId = 7, Details = details, CreatedAt = new DateTime(2026, 12, 4, 6, 0, 0, DateTimeKind.Utc),
        UserRole = "cashier", CashboxId = 3, Result = "success", SessionId = Guid.Parse("11111111-1111-1111-1111-111111111111"), CorrelationId = "req-1"
    };

    [Fact]
    public void LinkIsDeterministicAndDependsOnPreviousHash()
    {
        var first = AuditChain.Link(AuditChain.Genesis, Event(1));
        Assert.Equal(first, AuditChain.Link(AuditChain.Genesis, Event(1)));
        Assert.Equal(64, first.Length);
        Assert.NotEqual(AuditChain.Link(first, Event(2)), AuditChain.Link(AuditChain.Genesis, Event(2)));
    }

    [Fact]
    public void AnyFieldChangeBreaksTheLink()
    {
        var original = AuditChain.Link(AuditChain.Genesis, Event(1));
        Assert.NotEqual(original, AuditChain.Link(AuditChain.Genesis, Event(1, "{\"amount\":\"1.00\"}")));
        var changed = Event(1); changed.Result = "denied";
        Assert.NotEqual(original, AuditChain.Link(AuditChain.Genesis, changed));
        var moved = Event(1); moved.CreatedAt = moved.CreatedAt.AddTicks(10);
        Assert.NotEqual(original, AuditChain.Link(AuditChain.Genesis, moved));
    }

    [Fact]
    public void TimestampKindDoesNotChangeTheCanonicalForm()
    {
        var utc = Event(1);
        var unspecified = Event(1); unspecified.CreatedAt = DateTime.SpecifyKind(utc.CreatedAt, DateTimeKind.Unspecified);
        Assert.Equal(AuditChain.Canonical(utc), AuditChain.Canonical(unspecified));
    }
}

public sealed class SessionPolicyTests
{
    private static SecuritySettings Config(bool required, string? roles = null) => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["Security:RequireTwoFactor"] = required ? "true" : "false", ["Security:TwoFactorRoles"] = roles }).Build()
        .GetSection(SecuritySettings.SectionName).Get<SecuritySettings>()!;

    [Theory]
    [InlineData("admin")] [InlineData("accountant")] [InlineData("cashier")] [InlineData("manager")] [InlineData("auditor")]
    public void SecondFactorIsMandatoryForEveryRoleInProduction(string role)
    {
        Assert.True(TwoFactor.SetupRequired(Config(true), false, [role]));
        Assert.False(TwoFactor.SetupRequired(Config(true), true, [role]));
        Assert.False(TwoFactor.SetupRequired(Config(false), false, [role]));
    }

    [Fact]
    public void RoleListCanBeNarrowedForTrainingStand() =>
        Assert.False(TwoFactor.SetupRequired(Config(true, "admin"), false, ["cashier"]));

    [Fact]
    public void IdleSessionLocksAfterInterval()
    {
        var now = DateTime.UtcNow;
        var session = new UserSession { LastActivityAt = now.AddMinutes(-2), AbsoluteExpiresAt = now.AddHours(1) };
        Assert.False(Sessions.IsLocked(session, 3, now));
        Assert.True(Sessions.IsLocked(session, 1, now));
        session.LastActivityAt = now; session.LockedAt = now;
        Assert.True(Sessions.IsLocked(session, 3, now));
    }

    [Fact]
    public void RevokedOrExpiredSessionIsNotAlive()
    {
        var now = DateTime.UtcNow;
        Assert.True(Sessions.IsAlive(new UserSession { AbsoluteExpiresAt = now.AddMinutes(1) }, now));
        Assert.False(Sessions.IsAlive(new UserSession { AbsoluteExpiresAt = now.AddMinutes(-1) }, now));
        Assert.False(Sessions.IsAlive(new UserSession { AbsoluteExpiresAt = now.AddMinutes(1), RevokedAt = now }, now));
    }
}
