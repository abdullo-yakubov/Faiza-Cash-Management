namespace FaizaDistribution.Application.Automation;

/// <summary>
/// A signal produced by a background job. Jobs only read data: an alert asks a person to look, it never changes documents.
/// <c>Audience</c>: "admin" (administrators), "finance" (roles that see debts), "stock" (roles that read the warehouse).
/// <c>BranchId</c> null means the whole organisation, as for settlements without a branch.
/// </summary>
public sealed record AutomationAlert(string Job, string Code, string Severity, string Message, string Audience, long? BranchId);

/// <summary>Who is looking at the alerts: computed on the server from roles and assigned cashboxes.</summary>
public sealed record AlertViewer(bool IsAdmin, bool CanViewDebts, bool CanReadStock, long[] Branches);

public static class AutomationRules
{
    public const int MaxAttempts = 3;

    /// <summary>A job is due when it never finished or its interval has passed since the last finish (success or failure).</summary>
    public static bool IsDue(DateTimeOffset now, DateTimeOffset? lastFinished, TimeSpan interval, DateTimeOffset startedAt, TimeSpan startDelay) =>
        now - startedAt >= startDelay && (lastFinished is null || now - lastFinished.Value >= interval);

    /// <summary>Delay before retry number <paramref name="attempt"/> (1-based): 5 s, 20 s, 80 s…, capped at 5 minutes.</summary>
    public static TimeSpan Backoff(int attempt) =>
        TimeSpan.FromSeconds(Math.Min(300, 5 * Math.Pow(4, Math.Max(0, attempt - 1))));

    /// <summary>
    /// Admin sees everything. Others see alerts of their audience, either organisation-wide (no branch)
    /// or for a branch of one of their cashboxes.
    /// </summary>
    public static bool Visible(AutomationAlert alert, AlertViewer viewer)
    {
        if (viewer.IsAdmin) return true;
        var audience = alert.Audience switch
        {
            "finance" => viewer.CanViewDebts,
            "stock" => viewer.CanReadStock,
            _ => false,
        };
        return audience && (alert.BranchId is null || viewer.Branches.Contains(alert.BranchId.Value));
    }

    /// <summary>
    /// The last successful backup is overdue when scheduling is on and more than twice the interval has passed
    /// (or no backup ever succeeded once the service has run longer than the interval).
    /// </summary>
    public static bool BackupOverdue(DateTime nowUtc, DateTime? lastSuccessUtc, double intervalHours, DateTime serviceStartedUtc)
    {
        if (intervalHours <= 0) return false;
        var interval = TimeSpan.FromHours(intervalHours);
        return lastSuccessUtc is { } last ? nowUtc - last > 2 * interval : nowUtc - serviceStartedUtc > interval;
    }
}
