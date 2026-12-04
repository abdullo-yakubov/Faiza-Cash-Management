namespace FaizaDistribution.Api.Settings;

/// <summary>Browser origins of the web client, section <c>Frontend</c>.</summary>
public sealed class FrontendSettings
{
    public const string SectionName = "Frontend";
    private const char Separator = ';';
    private static readonly string[] DefaultOrigins = ["http://localhost:8085", "http://127.0.0.1:8085"];

    /// <summary>Semicolon-separated list of allowed origins.</summary>
    public string? Origins { get; set; }

    /// <summary>Single origin; used when <see cref="Origins"/> is not set. Also the base of password reset links.</summary>
    public string? Origin { get; set; }

    public string[] AllowedOrigins()
    {
        var origins = (Origins ?? Origin ?? string.Join(Separator, DefaultOrigins))
            .Split(Separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return origins.Length == 0 ? DefaultOrigins : origins;
    }
}
