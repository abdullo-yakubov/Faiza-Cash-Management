namespace FaizaDistribution.Api.Settings;

/// <summary>First administrator created on an empty database, section <c>Seed</c>.</summary>
public sealed class SeedSettings
{
    public const string SectionName = "Seed";

    private const string DefaultAdminLogin = "admin";
    private string? _adminLogin;

    public string AdminLogin { get => _adminLogin ?? DefaultAdminLogin; set => _adminLogin = value; }

    /// <summary>Secret: the administrator must change it at first sign-in.</summary>
    public string? AdminPassword { get; set; }
}
