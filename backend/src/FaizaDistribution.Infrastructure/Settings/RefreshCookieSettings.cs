namespace FaizaDistribution.Infrastructure.Settings;

/// <summary>Refresh token cookie settings, section <c>RefreshCookie</c>.</summary>
public sealed class RefreshCookieSettings
{
    public const string SectionName = "RefreshCookie";
    private const string DefaultSameSite = "Strict";
    private string? _sameSite;

    /// <summary>When not set, the cookie is secure exactly when the request came over HTTPS.</summary>
    public bool? Secure { get; set; }

    /// <summary>Strict, Lax or None. A null value in configuration falls back to Strict.</summary>
    public string SameSite { get => _sameSite ?? DefaultSameSite; set => _sameSite = value; }
}
