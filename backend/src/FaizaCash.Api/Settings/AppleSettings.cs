namespace FaizaDistribution.Api.Settings;

/// <summary>Sign in with Apple, section <c>Apple</c>. The feature is off until all three values are set.</summary>
public sealed class AppleSettings
{
    public const string SectionName = "Apple";

    public string? ClientId { get; set; }

    /// <summary>Secret: set it through user-secrets or the <c>Apple__ClientSecret</c> environment variable.</summary>
    public string? ClientSecret { get; set; }

    public string? RedirectUri { get; set; }

    /// <summary>Apple subject identifier to employee id. Only listed Apple IDs can sign in.</summary>
    public Dictionary<string, string> Accounts { get; set; } = new(StringComparer.Ordinal);
}
