namespace FaizaDistribution.Domain;

/// <summary>Сеанс входа сотрудника. Один вход с устройства — один сеанс; refresh-токены сеанса ротируются.</summary>
public class UserSession
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime LastActivityAt { get; set; } = DateTime.UtcNow;
    public DateTime AbsoluteExpiresAt { get; set; }
    public DateTime? LockedAt { get; set; }
    public int UnlockFailures { get; set; }
    public DateTime? RevokedAt { get; set; }
    public string? RevokeReason { get; set; }
    public string IpAddress { get; set; } = "";
    public string UserAgent { get; set; } = "";
    public string DeviceHash { get; set; } = "";
}
