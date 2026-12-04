namespace FaizaDistribution.Api.Settings;

/// <summary>Password recovery mail, section <c>Recovery</c>. Mail is off until <see cref="SmtpHost"/> is set.</summary>
public sealed class RecoverySettings
{
    public const string SectionName = "Recovery";
    public const int DefaultSmtpPort = 587;

    /// <summary>Base address of reset links; falls back to <c>Frontend:Origin</c>.</summary>
    public string? Origin { get; set; }

    public string? SmtpHost { get; set; }

    /// <summary>Not set means <see cref="DefaultSmtpPort"/>.</summary>
    public int? SmtpPort { get; set; }

    /// <summary>Not set means on. Always on in Production.</summary>
    public bool? SmtpSsl { get; set; }

    public string? From { get; set; }

    public string? SmtpUser { get; set; }

    /// <summary>Secret: set it through user-secrets or the <c>Recovery__SmtpPassword</c> environment variable.</summary>
    public string? SmtpPassword { get; set; }
}
