namespace FaizaDistribution.Domain;

public class UserRole
{
    public Guid UserId { get; set; }
    public short RoleId { get; set; }
    public User User { get; set; } = null!;
    public Role Role { get; set; } = null!;
}
