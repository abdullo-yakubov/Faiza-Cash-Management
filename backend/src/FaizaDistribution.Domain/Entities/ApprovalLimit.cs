namespace FaizaDistribution.Domain;

/// <summary>
/// Правило согласования расходов. Kind = requirement: расход от <see cref="Threshold"/> требует <see cref="Levels"/>
/// разных согласующих; Kind = authority: согласующий может одобрить документ не дороже <see cref="Threshold"/>.
/// Область: роль, сотрудник, филиал или категория (одно из полей, остальные пустые).
/// </summary>
public class ApprovalLimit
{
    public long Id { get; set; }
    public string Kind { get; set; } = "requirement";
    public string Scope { get; set; } = "role";
    public string? Role { get; set; }
    public Guid? UserId { get; set; }
    public long? BranchId { get; set; }
    public long? CategoryId { get; set; }
    public decimal Threshold { get; set; }
    public int Levels { get; set; } = 1;
    public bool Active { get; set; } = true;
    public Guid CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
