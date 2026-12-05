namespace FaizaDistribution.Application;

/// <summary>Правило согласования без привязки к EF (см. сущность ApprovalLimit).</summary>
public sealed record ApprovalLimitRule(string Kind, string Scope, string? Role, Guid? UserId, long? BranchId, long? CategoryId, decimal Threshold, int Levels);

/// <summary>
/// Настраиваемое согласование расходов (V10). Действует самое строгое из совпавших правил:
/// число согласующих = максимум уровней среди правил-требований, порог которых не выше суммы.
/// Порог организации (V8.1) сохраняется как правило первого уровня. Сторно и стороны переводов не согласуются
/// (сторно создаёт бухгалтер с основанием, перевод проводится одной транзакцией с проверкой остатка).
/// </summary>
public static class ApprovalPolicyRules
{
    public const string Requirement = "requirement", Authority = "authority";
    public static readonly string[] Scopes = ["role", "user", "branch", "category"];
    public const int MaxLevels = 3;

    public static int RequiredLevels(IEnumerable<ApprovalLimitRule> rules, decimal? organizationThreshold, string type, decimal amount,
        bool isReversal, long? transferId, IReadOnlyCollection<string> authorRoles, Guid authorId, long branchId, long categoryId)
    {
        if (type != "expense" || isReversal || transferId is not null) return 0;
        var levels = organizationThreshold is > 0 && amount >= organizationThreshold.Value ? 1 : 0;
        foreach (var rule in rules.Where(r => r.Kind == Requirement && amount >= r.Threshold && Matches(r, authorRoles, authorId, branchId, categoryId)))
            levels = Math.Max(levels, Math.Clamp(rule.Levels, 1, MaxLevels));
        return levels;
    }

    /// <summary>
    /// Полномочия согласующего: если для его роли или для него лично заданы лимиты, сумма не должна превышать
    /// наибольший из них. Без лимитов действует прежнее правило V8.1 (любая роль-согласующий).
    /// </summary>
    public static bool CanApproveAmount(IEnumerable<ApprovalLimitRule> rules, IReadOnlyCollection<string> approverRoles, Guid approverId, decimal amount)
    {
        var own = rules.Where(r => r.Kind == Authority && (r.Scope == "user" && r.UserId == approverId || r.Scope == "role" && r.Role is not null && approverRoles.Contains(r.Role))).ToList();
        return own.Count == 0 || amount <= own.Max(r => r.Threshold);
    }

    public static bool Matches(ApprovalLimitRule rule, IReadOnlyCollection<string> roles, Guid userId, long branchId, long categoryId) => rule.Scope switch
    {
        "role" => rule.Role is not null && roles.Contains(rule.Role),
        "user" => rule.UserId == userId,
        "branch" => rule.BranchId == branchId,
        "category" => rule.CategoryId == categoryId,
        _ => false
    };

    /// <summary>Проверка правила перед сохранением; null — правило корректно.</summary>
    public static string? Validate(string? kind, string? scope, string? role, Guid? userId, long? branchId, long? categoryId, decimal threshold, int levels)
    {
        if (kind is not (Requirement or Authority)) return "Тип правила: requirement или authority.";
        if (scope is null || !Scopes.Contains(scope)) return "Область правила: role, user, branch или category.";
        if (kind == Authority && scope is not ("role" or "user")) return "Полномочия согласующего задаются для роли или сотрудника.";
        var filled = (role is null ? 0 : 1) + (userId is null ? 0 : 1) + (branchId is null ? 0 : 1) + (categoryId is null ? 0 : 1);
        var matching = scope switch { "role" => role is "accountant" or "cashier" or "manager", "user" => userId is not null, "branch" => branchId is not null, _ => categoryId is not null };
        if (filled != 1 || !matching) return "Заполните ровно одно поле, соответствующее области правила.";
        if (!(threshold >= 0 && threshold <= 9999999999999999.99m && decimal.Round(threshold, 2) == threshold)) return "Некорректный порог суммы.";
        if (kind == Requirement && (levels < 1 || levels > MaxLevels)) return $"Число уровней согласования — от 1 до {MaxLevels}.";
        return null;
    }
}
