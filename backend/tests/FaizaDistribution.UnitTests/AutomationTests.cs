using FaizaDistribution.Application.Analytics;
using FaizaDistribution.Application.Automation;
using FaizaDistribution.Infrastructure.Analytics;
using FaizaDistribution.Infrastructure.Automation;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace FaizaDistribution.UnitTests;

public class AutomationRulesTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 4, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void JobWaitsForStartDelayThenRunsOnInterval()
    {
        var delay = TimeSpan.FromMinutes(1); var interval = TimeSpan.FromHours(1);
        Assert.False(AutomationRules.IsDue(Start.AddSeconds(30), null, interval, Start, delay));
        Assert.True(AutomationRules.IsDue(Start.AddMinutes(1), null, interval, Start, delay));
        Assert.False(AutomationRules.IsDue(Start.AddMinutes(30), Start.AddMinutes(2), interval, Start, delay));
        Assert.True(AutomationRules.IsDue(Start.AddMinutes(62), Start.AddMinutes(2), interval, Start, delay));
    }

    [Fact]
    public void BackoffGrowsAndIsCapped()
    {
        Assert.Equal(TimeSpan.FromSeconds(5), AutomationRules.Backoff(1));
        Assert.Equal(TimeSpan.FromSeconds(20), AutomationRules.Backoff(2));
        Assert.Equal(TimeSpan.FromSeconds(80), AutomationRules.Backoff(3));
        Assert.Equal(TimeSpan.FromMinutes(5), AutomationRules.Backoff(10));
    }

    [Fact]
    public void AlertsAreVisibleOnlyToTheirAudienceAndBranches()
    {
        var branchDebt = new AutomationAlert("debt-control", "debt_overdue_90", "danger", "x", "finance", 2);
        var orgDebt = branchDebt with { BranchId = null };
        var adminOnly = new AutomationAlert("backup-monitor", "backup_overdue", "danger", "x", "admin", null);
        var stock = new AutomationAlert("stock-control", "lots_expiring", "warning", "x", "stock", 2);

        var cashier = new AlertViewer(false, false, false, [2]);
        var accountantBranch1 = new AlertViewer(false, true, true, [1]);
        var accountantBranch2 = new AlertViewer(false, true, true, [2]);
        var admin = new AlertViewer(true, true, true, []);

        Assert.False(AutomationRules.Visible(branchDebt, cashier));
        Assert.False(AutomationRules.Visible(stock, cashier));
        Assert.False(AutomationRules.Visible(branchDebt, accountantBranch1));
        Assert.True(AutomationRules.Visible(orgDebt, accountantBranch1));
        Assert.True(AutomationRules.Visible(branchDebt, accountantBranch2));
        Assert.False(AutomationRules.Visible(adminOnly, accountantBranch2));
        Assert.True(AutomationRules.Visible(adminOnly, admin));
        Assert.True(AutomationRules.Visible(branchDebt, admin));
    }

    [Fact]
    public void BackupIsOverdueAfterTwoIntervals()
    {
        var now = new DateTime(2026, 12, 4, 12, 0, 0, DateTimeKind.Utc);
        var started = now.AddDays(-10);
        Assert.False(AutomationRules.BackupOverdue(now, null, 0, started));
        Assert.False(AutomationRules.BackupOverdue(now, now.AddHours(-47), 24, started));
        Assert.True(AutomationRules.BackupOverdue(now, now.AddHours(-49), 24, started));
        Assert.True(AutomationRules.BackupOverdue(now, null, 24, started));
        Assert.False(AutomationRules.BackupOverdue(now, null, 24, now.AddHours(-1)));
    }
}

public class AutomationRunnerTests
{
    private sealed class CountingJob(Func<int, Task<JobResult>> body) : IAutomationJob
    {
        public int Calls;
        public string Name => "test-job";
        public string Description => "test";
        public TimeSpan Interval => TimeSpan.FromHours(1);
        public Task<JobResult> RunAsync(IServiceProvider services, CancellationToken ct) => body(Interlocked.Increment(ref Calls));
    }

    private static AutomationRunner Runner(IAutomationJob job, AutomationState state) =>
        new([job], state, new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new AutomationSettings()),
            // An unreachable database: the advisory lock fails and the runner must report it instead of running blind.
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            { ["ConnectionStrings:CashDb"] = "Host=127.0.0.1;Port=1;Database=faiza_none;Username=x;Password=x;Timeout=1" }).Build(),
            NullLogger<AutomationRunner>.Instance);

    [Fact]
    public async Task UnavailableDatabaseFailsTheRunWithoutCallingTheJob()
    {
        var job = new CountingJob(_ => Task.FromResult(new JobResult("ok", [])));
        var state = new AutomationState();
        await Runner(job, state).RunAsync(job, "test");
        var status = state.Status(job);
        Assert.Equal(0, job.Calls);
        Assert.Equal("failed", status.State);
        Assert.Contains("База данных недоступна", status.Error);
    }

    [Fact]
    public void SecondRunOfTheSameJobIsRejectedWhileTheFirstHoldsTheGuard()
    {
        var state = new AutomationState();
        Assert.True(state.TryEnter("x"));
        Assert.False(state.TryEnter("x"));
        state.Exit("x");
        Assert.True(state.TryEnter("x"));
    }

    [Fact]
    public void SuccessfulRunReplacesPreviousAlertsInsteadOfAddingThem()
    {
        var state = new AutomationState();
        var alert = new AutomationAlert("j", "c", "info", "m", "admin", null);
        state.Succeeded("j", DateTimeOffset.UtcNow, new JobResult("1", [alert, alert]));
        state.Succeeded("j", DateTimeOffset.UtcNow, new JobResult("2", [alert]));
        Assert.Single(state.AlertsFor(new AlertViewer(true, true, true, [])));
    }
}

public class AnalyticsCacheTests
{
    private static AnalyticsScope Scope(long[] boxes, long[]? branches, bool debts) => new(Guid.NewGuid(), boxes, branches, debts, false, []);

    [Fact]
    public void KeyDependsOnScopeContentNotOnTheUser()
    {
        Assert.Equal(AnalyticsCache.ScopeKey(Scope([1, 2], [1], true)), AnalyticsCache.ScopeKey(Scope([2, 1], [1], true)));
        Assert.NotEqual(AnalyticsCache.ScopeKey(Scope([1, 2], [1], true)), AnalyticsCache.ScopeKey(Scope([1, 2], [1], false)));
        Assert.NotEqual(AnalyticsCache.ScopeKey(Scope([1, 2], [1], true)), AnalyticsCache.ScopeKey(Scope([1], [1], true)));
        Assert.NotEqual(AnalyticsCache.ScopeKey(Scope([1, 2], [1], true)), AnalyticsCache.ScopeKey(Scope([1, 2], null, true)));
    }

    [Fact]
    public async Task ConcurrentIdenticalRequestsComputeOnceAndFailuresAreNotCached()
    {
        var cache = new AnalyticsCache(new MemoryCache(new MemoryCacheOptions()), Options.Create(new AnalyticsSettings { CacheSeconds = 60 }));
        var calls = 0;
        var gate = new TaskCompletionSource();
        async Task<int> Slow(CancellationToken _) { Interlocked.Increment(ref calls); await gate.Task; return 42; }
        var a = cache.GetOrAddAsync("k", Slow, CancellationToken.None);
        var b = cache.GetOrAddAsync("k", Slow, CancellationToken.None);
        gate.SetResult();
        Assert.Equal(42, await a); Assert.Equal(42, await b);
        Assert.Equal(1, calls);

        await Assert.ThrowsAsync<InvalidOperationException>(() => cache.GetOrAddAsync<int>("bad", _ => throw new InvalidOperationException(), CancellationToken.None));
        Assert.Equal(7, await cache.GetOrAddAsync("bad", _ => Task.FromResult(7), CancellationToken.None));
    }

    [Fact]
    public async Task ZeroLifetimeDisablesTheCache()
    {
        var cache = new AnalyticsCache(new MemoryCache(new MemoryCacheOptions()), Options.Create(new AnalyticsSettings { CacheSeconds = 0 }));
        var calls = 0;
        await cache.GetOrAddAsync("k", _ => Task.FromResult(Interlocked.Increment(ref calls)), CancellationToken.None);
        await cache.GetOrAddAsync("k", _ => Task.FromResult(Interlocked.Increment(ref calls)), CancellationToken.None);
        Assert.Equal(2, calls);
    }
}
