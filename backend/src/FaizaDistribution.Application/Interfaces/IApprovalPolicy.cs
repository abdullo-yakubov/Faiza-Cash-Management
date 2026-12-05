using FaizaDistribution.Domain;

namespace FaizaDistribution.Application;

/// <summary>Настраиваемое согласование V10 (лимиты по ролям, сотрудникам, филиалам и категориям).</summary>
public interface IApprovalPolicy
{
    /// <summary>Сколько разных согласующих нужно документу по текущим правилам (0 — не нужно).</summary>
    Task<int> RequiredLevels(CashOperation operation, CancellationToken ct = default);
    /// <summary>Есть ли у согласующего полномочия на эту сумму.</summary>
    Task<bool> CanApproveAmount(Guid approverId, decimal amount, CancellationToken ct = default);
    /// <summary>Число согласующих для банковского платежа (V10): те же правила и порог организации, что для расходных кассовых документов.</summary>
    Task<int> RequiredLevelsForPayment(Guid authorId, long branchId, long? categoryId, decimal amount, CancellationToken ct = default);
    /// <summary>Действующие согласования после последней отправки: от разных активных сотрудников с ролью согласующего и доступом к кассе.</summary>
    Task<int> ValidApprovals(CashOperation operation, CancellationToken ct = default);
}
