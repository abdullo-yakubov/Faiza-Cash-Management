namespace FaizaCash.Api;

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

    public static readonly IReadOnlyDictionary<string, int> DefaultPermitsPerMinute = new Dictionary<string, int>
    {
        [Login] = 15,
        [Password] = 10,
        [Session] = 120,
        [Backup] = 10,
        [Search] = 60,
    };
}
