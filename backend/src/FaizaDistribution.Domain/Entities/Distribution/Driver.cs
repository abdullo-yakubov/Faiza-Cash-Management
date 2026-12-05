namespace FaizaDistribution.Domain;

/// <summary>Водитель филиала. Может не быть пользователем системы.</summary>
public class Driver
{
    public long Id { get; set; }
    public long BranchId { get; set; }
    public Branch Branch { get; set; } = null!;
    public string FullName { get; set; } = "";
    public string? Phone { get; set; }
    public string LicenseNumber { get; set; } = "";
    public Guid? UserId { get; set; }
    public bool Active { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
