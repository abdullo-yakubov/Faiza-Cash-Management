namespace FaizaDistribution.Infrastructure.Settings;

/// <summary>Access token signing settings, section <c>Jwt</c>.</summary>
public sealed class JwtSettings
{
    public const string SectionName = "Jwt";
    public const int MinimumKeyLength = 32;

    /// <summary>HMAC signing key. Secret: set it through user-secrets or the <c>Jwt__Key</c> environment variable.</summary>
    public string? Key { get; set; }

    private const string DefaultName = "FaizaCash";
    private string? _issuer;
    private string? _audience;

    // A null value in configuration falls back to the default, like the former `configuration[key] ?? default`.
    public string Issuer { get => _issuer ?? DefaultName; set => _issuer = value; }

    public string Audience { get => _audience ?? DefaultName; set => _audience = value; }
}
