namespace FaizaDistribution.Api;

/// <summary>
/// Names and default per-address limits (requests per minute) of rate limiting policies.
/// A limit can be overridden with <c>RateLimits:&lt;policy&gt;</c>, for example on a test stand.
/// </summary>
public static class RateLimitPolicies
{
    public const string Login = "login";
    public const string Password = "password";
    public const string Session = "session";
    public const string Backup = "backup";
    public const string Search = "search";
    /// <summary>Read-only analytics, BI and job status: heavy aggregate queries.</summary>
    public const string Analytics = "analytics";
    /// <summary>Assistant questions: may call the optional local language model.</summary>
    public const string Assistant = "assistant";
    /// <summary>Manual start of a background job by an administrator.</summary>
    public const string Jobs = "jobs";
    /// <summary>Integration API v1 for external accounting systems (one service account per system).</summary>
    public const string Integration = "integration";

    public static readonly IReadOnlyDictionary<string, int> DefaultPermitsPerMinute = new Dictionary<string, int>
    {
        [Analytics] = 60,
        [Assistant] = 20,
        [Jobs] = 10,
        [Integration] = 120,
        [Login] = 15,
        [Password] = 10,
        [Session] = 120,
        [Backup] = 10,
        [Search] = 60,
    };
}
