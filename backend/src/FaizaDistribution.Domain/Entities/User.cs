namespace FaizaDistribution.Domain;

public class User
{
    public string? Email { get; set; }
    public string? EmployeeCode { get; set; }
    public string? Position { get; set; }
    public string? Phone { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? TotpSecret { get; set; }
    public bool TotpEnabled { get; set; }
    public long TotpLastStep { get; set; }
    public string[] RecoveryCodes { get; set; } = [];
    public long SessionVersion { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Login { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string FullName { get; set; } = "";
    public bool Active { get; set; } = true;
    public bool MustChangePassword { get; set; } = true;
    public List<UserRole> UserRoles { get; set; } = [];
}
