namespace FaizaDistribution.Infrastructure.Settings;

/// <summary>Organisation security policy, section <c>Security</c>.</summary>
public sealed class SecuritySettings
{
    public const string SectionName = "Security";
    public const string AllRoles = "admin,accountant,cashier,manager,auditor";
    private string? _twoFactorRoles;

    /// <summary>Every employee in <see cref="TwoFactorRoles"/> must set up a second factor before working.</summary>
    public bool RequireTwoFactor { get; set; }

    /// <summary>The administrator manages people and settings but cannot work with money.</summary>
    public bool SeparateAdminDuties { get; set; }

    /// <summary>When false, an administrator issues a one-time reset link instead of typing a password. Not set means allowed.</summary>
    public bool? AllowAdminPasswordSet { get; set; }

    public bool AdminCanSetPassword => AllowAdminPasswordSet ?? true;

    /// <summary>Comma-separated role codes that need a second factor; narrow it only for a training stand.</summary>
    public string TwoFactorRoles { get => _twoFactorRoles ?? AllRoles; set => _twoFactorRoles = value; }
}
