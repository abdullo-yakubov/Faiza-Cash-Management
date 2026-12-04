using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using FaizaDistribution.Application.Automation;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace FaizaDistribution.Infrastructure.Automation;

/// <summary>Automation settings, section <c>Automation</c>.</summary>
public sealed class AutomationSettings
{
    public const string SectionName = "Automation";
    public bool Enabled { get; set; } = true;
    /// <summary>Delay after start before the first runs, so that start-up is not slowed down.</summary>
    public int StartDelaySeconds { get; set; } = 60;
    public int TickSeconds { get; set; } = 30;
    /// <summary>Upper bound of one attempt; the job is cancelled after it.</summary>
    public int TimeoutSeconds { get; set; } = 300;
    /// <summary>Job names that must not run on this instance.</summary>
    public string[] Disabled { get; set; } = [];
}

/// <summary>
/// A background job. It reads data and returns alerts; it must not create, post, approve or delete documents.
/// Re-running a job is harmless: its alerts replace the previous ones instead of being added again.
/// </summary>
public interface IAutomationJob
{
    string Name { get; }
    string Description { get; }
    TimeSpan Interval { get; }
    Task<JobResult> RunAsync(IServiceProvider services, CancellationToken ct);
}

public sealed record JobResult(string Summary, IReadOnlyList<AutomationAlert> Alerts);

public sealed record JobStatus(string Name, string Description, double IntervalMinutes, string State, DateTimeOffset? LastStartedAt,
    DateTimeOffset? LastFinishedAt, DateTimeOffset? LastSuccessAt, int Attempts, string? Summary, string? Error, int Alerts);

/// <summary>Process-wide job state and current alerts (memory; rebuilt by the next run after a restart).</summary>
public sealed class AutomationState
{
    private sealed class Entry
    {
        public int Running;
        public DateTimeOffset? LastStartedAt, LastFinishedAt, LastSuccessAt;
        public int Attempts;
        public string State = "pending";
        public string? Summary, Error;
        public IReadOnlyList<AutomationAlert> Alerts = [];
    }

    private readonly ConcurrentDictionary<string, Entry> entries = new();
    public DateTimeOffset StartedAt { get; } = DateTimeOffset.UtcNow;

    private Entry Get(string name) => entries.GetOrAdd(name, _ => new Entry());

    /// <summary>In-process guard: only one run of a job at a time.</summary>
    public bool TryEnter(string name) => Interlocked.CompareExchange(ref Get(name).Running, 1, 0) == 0;
    public void Exit(string name) => Volatile.Write(ref Get(name).Running, 0);

    public void Started(string name, DateTimeOffset at) { var e = Get(name); e.LastStartedAt = at; e.State = "running"; e.Attempts = 0; e.Error = null; }
    public void Attempt(string name, int attempt) => Get(name).Attempts = attempt;
    public void Succeeded(string name, DateTimeOffset at, JobResult result) { var e = Get(name); e.LastFinishedAt = at; e.LastSuccessAt = at; e.State = "success"; e.Summary = result.Summary; e.Alerts = result.Alerts; }
    public void Failed(string name, DateTimeOffset at, string error) { var e = Get(name); e.LastFinishedAt = at; e.State = "failed"; e.Error = error; }
    public void Skipped(string name, DateTimeOffset at, string reason) { var e = Get(name); e.LastFinishedAt = at; e.State = "skipped"; e.Summary = reason; }
    public DateTimeOffset? LastFinished(string name) => Get(name).LastFinishedAt;

    public JobStatus Status(IAutomationJob job)
    {
        var e = Get(job.Name);
        return new(job.Name, job.Description, job.Interval.TotalMinutes, Volatile.Read(ref e.Running) == 1 ? "running" : e.State,
            e.LastStartedAt, e.LastFinishedAt, e.LastSuccessAt, e.Attempts, e.Summary, e.Error, e.Alerts.Count);
    }

    public IReadOnlyList<AutomationAlert> AlertsFor(AlertViewer viewer) =>
        entries.Values.SelectMany(x => x.Alerts).Where(a => AutomationRules.Visible(a, viewer)).ToList();
}

/// <summary>
/// Runs the registered jobs on their intervals. Protection against concurrent runs: an in-process flag and a
/// PostgreSQL advisory lock (several API instances). Each run gets retries with backoff, a timeout and the host's
/// stopping token; outcomes are logged as structured events.
/// </summary>
public sealed class AutomationRunner(IEnumerable<IAutomationJob> jobs, AutomationState state, IServiceScopeFactory scopes,
    IOptions<AutomationSettings> options, IConfiguration configuration, ILogger<AutomationRunner> logger) : BackgroundService
{
    private readonly AutomationSettings settings = options.Value;
    private readonly IAutomationJob[] all = jobs.ToArray();
    private CancellationToken stopping = CancellationToken.None;

    public IReadOnlyList<IAutomationJob> Jobs => all;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        stopping = stoppingToken;
        if (!settings.Enabled) { logger.LogInformation("Automation is disabled."); return; }
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Clamp(settings.TickSeconds, 5, 3600)));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            foreach (var job in all.Where(j => !settings.Disabled.Contains(j.Name, StringComparer.OrdinalIgnoreCase)))
            {
                if (!AutomationRules.IsDue(DateTimeOffset.UtcNow, state.LastFinished(job.Name), job.Interval, state.StartedAt, TimeSpan.FromSeconds(settings.StartDelaySeconds)))
                    continue;
                await RunAsync(job, "schedule");
            }
        }
    }

    /// <summary>Starts a job now unless it is already running. Returns false when it is running or unknown.</summary>
    public bool Trigger(string name)
    {
        var job = all.FirstOrDefault(j => j.Name == name);
        if (job is null || settings.Disabled.Contains(name, StringComparer.OrdinalIgnoreCase)) return false;
        if (!state.TryEnter(name)) return false;
        state.Exit(name);
        _ = Task.Run(() => RunAsync(job, "manual"));
        return true;
    }

    public async Task RunAsync(IAutomationJob job, string trigger)
    {
        if (!state.TryEnter(job.Name)) return;
        try
        {
            state.Started(job.Name, DateTimeOffset.UtcNow);
            var (lockConnection, lockError) = await TryAdvisoryLock(job.Name);
            await using var _ = lockConnection;
            if (lockError)
            {
                state.Failed(job.Name, DateTimeOffset.UtcNow, "База данных недоступна: задача не запущена.");
                return;
            }
            if (lockConnection is null)
            {
                state.Skipped(job.Name, DateTimeOffset.UtcNow, "Задача уже выполняется другим экземпляром.");
                logger.LogInformation("Automation job {Job} skipped: locked by another instance", job.Name);
                return;
            }
            for (var attempt = 1; attempt <= AutomationRules.MaxAttempts; attempt++)
            {
                state.Attempt(job.Name, attempt);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stopping);
                timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(settings.TimeoutSeconds, 10, 3600)));
                var started = DateTimeOffset.UtcNow;
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    var result = await job.RunAsync(scope.ServiceProvider, timeout.Token);
                    state.Succeeded(job.Name, DateTimeOffset.UtcNow, result);
                    logger.LogInformation("Automation job {Job} ({Trigger}) succeeded in {ElapsedMs} ms, attempt {Attempt}, alerts {Alerts}",
                        job.Name, trigger, (int)(DateTimeOffset.UtcNow - started).TotalMilliseconds, attempt, result.Alerts.Count);
                    return;
                }
                catch (OperationCanceledException) when (stopping.IsCancellationRequested)
                {
                    state.Failed(job.Name, DateTimeOffset.UtcNow, "Остановлено при завершении работы сервиса.");
                    return;
                }
                catch (Exception ex)
                {
                    logger.LogWarning("Automation job {Job} attempt {Attempt} failed ({ErrorType})", job.Name, attempt, ex.GetType().Name);
                    if (attempt == AutomationRules.MaxAttempts)
                    {
                        state.Failed(job.Name, DateTimeOffset.UtcNow, ex is OperationCanceledException ? "Превышено время выполнения." : "Ошибка выполнения: " + ex.GetType().Name);
                        logger.LogError("Automation job {Job} failed after {Attempts} attempts", job.Name, attempt);
                        return;
                    }
                    try { await Task.Delay(AutomationRules.Backoff(attempt), stopping); }
                    catch (OperationCanceledException) { state.Failed(job.Name, DateTimeOffset.UtcNow, "Остановлено при завершении работы сервиса."); return; }
                }
            }
        }
        finally { state.Exit(job.Name); }
    }

    /// <summary>Session-level advisory lock held on its own connection for the whole run; closing the connection releases it.</summary>
    private async Task<(NpgsqlConnection? Connection, bool Error)> TryAdvisoryLock(string name)
    {
        var key = BitConverter.ToInt64(SHA256.HashData(Encoding.UTF8.GetBytes("faiza-automation:" + name)), 0);
        var connection = new NpgsqlConnection(configuration.GetConnectionString("CashDb"));
        try
        {
            await connection.OpenAsync(stopping);
            await using var command = new NpgsqlCommand("SELECT pg_try_advisory_lock(@key)", connection);
            command.Parameters.AddWithValue("key", key);
            if (await command.ExecuteScalarAsync(stopping) is true) return (connection, false);
            await connection.DisposeAsync();
            return (null, false);
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException or System.Net.Sockets.SocketException)
        {
            logger.LogWarning("Automation lock unavailable for {Job} ({ErrorType})", name, ex.GetType().Name);
            await connection.DisposeAsync();
            return (null, true);
        }
    }
}
