using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Infrastructure;

/// <summary>Правила согласования из таблицы ApprovalLimits и порога организации (см. <see cref="ApprovalPolicyRules"/>).</summary>
public sealed class ApprovalPolicy(CashDb db) : IApprovalPolicy
{
    static readonly string[] ApproverRoles = ["accountant", "manager"];

    public async Task<int> RequiredLevels(CashOperation o, CancellationToken ct = default)
    {
        var threshold = await db.Organizations.Select(x => x.ApprovalThreshold).SingleAsync(ct);
        var rules = await Rules(ApprovalPolicyRules.Requirement, ct);
        var roles = await db.UserRoles.Where(x => x.UserId == o.CreatedBy).Select(x => x.Role.Code).ToListAsync(ct);
        var branch = await db.Cashboxes.Where(x => x.Id == o.CashboxId).Select(x => x.BranchId).SingleAsync(ct);
        return ApprovalPolicyRules.RequiredLevels(rules, threshold, o.Type, o.Amount, o.IsReversal, o.TransferId, roles, o.CreatedBy, branch, o.CategoryId);
    }

    public async Task<int> RequiredLevelsForPayment(Guid authorId, long branchId, long? categoryId, decimal amount, CancellationToken ct = default)
    {
        var threshold = await db.Organizations.Select(x => x.ApprovalThreshold).SingleAsync(ct);
        var rules = await Rules(ApprovalPolicyRules.Requirement, ct);
        var roles = await db.UserRoles.Where(x => x.UserId == authorId).Select(x => x.Role.Code).ToListAsync(ct);
        return ApprovalPolicyRules.RequiredLevels(rules, threshold, "expense", amount, false, null, roles, authorId, branchId, categoryId ?? 0);
    }

    public async Task<bool> CanApproveAmount(Guid approverId, decimal amount, CancellationToken ct = default)
    {
        var rules = await Rules(ApprovalPolicyRules.Authority, ct);
        var roles = await db.UserRoles.Where(x => x.UserId == approverId).Select(x => x.Role.Code).ToListAsync(ct);
        return ApprovalPolicyRules.CanApproveAmount(rules, roles, approverId, amount);
    }

    public async Task<int> ValidApprovals(CashOperation o, CancellationToken ct = default)
    {
        // Согласования считаются только после последней отправки: исправленный и заново отправленный документ согласуется заново.
        var lastSubmit = await db.Approvals.Where(a => a.OperationId == o.Id && a.Action == "submitted").MaxAsync(a => (long?)a.Id, ct) ?? 0;
        var actors = await db.Approvals.Where(a => a.OperationId == o.Id && a.Id > lastSubmit && (a.Action == "approved" || a.Action == "approved_level") && a.Amount == o.Amount && a.ActorId != o.CreatedBy)
            .Select(a => a.ActorId).Distinct().ToListAsync(ct);
        if (actors.Count == 0) return 0;
        // Полномочия перепроверяются: уволенный, лишённый роли или доступа к кассе согласующий не засчитывается.
        return await db.Users.Where(u => actors.Contains(u.Id) && u.Active
                && db.UserRoles.Any(r => r.UserId == u.Id && ApproverRoles.Contains(r.Role.Code))
                && (db.UserRoles.Any(r => r.UserId == u.Id && r.Role.Code == "admin") || db.CashAccess.Any(a => a.UserId == u.Id && a.CashboxId == o.CashboxId)))
            .CountAsync(ct);
    }

    async Task<List<ApprovalLimitRule>> Rules(string kind, CancellationToken ct) =>
        await db.ApprovalLimits.AsNoTracking().Where(x => x.Active && x.Kind == kind)
            .Select(x => new ApprovalLimitRule(x.Kind, x.Scope, x.Role, x.UserId, x.BranchId, x.CategoryId, x.Threshold, x.Levels)).ToListAsync(ct);
}
