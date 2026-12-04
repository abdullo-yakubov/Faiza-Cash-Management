using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Infrastructure.Services.Distribution;

/// <summary>
/// Проверка ссылки операционного расхода (автопарк, маркетинг) на уже проведённый платёж. Деньги учитываются один раз —
/// в кассе или банке; расход модуля только ссылается на документ. Документ должен быть проведённым расходом без сторно,
/// с той же суммой, в доступной сотруднику кассе или на видимом счёте. Уникальные индексы не дают сослаться дважды.
/// </summary>
public static class PaymentLink
{
    public static async Task Require(CashDb db, ICashboxAccess access, Guid actor, long[]? branches, long? operationId, long? bankTransactionId, decimal amount, CancellationToken ct)
    {
        if (operationId.HasValue && bankTransactionId.HasValue) throw new BusinessException("Укажите либо кассовый документ, либо банковскую строку.", 400);
        if (operationId is { } op)
        {
            var o = await db.Operations.AsNoTracking().SingleOrDefaultAsync(x => x.Id == op, ct) ?? throw new BusinessException("Кассовый документ не найден.", 400);
            await access.Require(actor, o.CashboxId, ct);
            if (o.Status != "posted" || o.Type != "expense" || o.IsReversal || o.ReversalId.HasValue) throw new BusinessException("Нужен проведённый расходный кассовый документ без сторно.", 409);
            if (o.Amount != amount) throw new BusinessException("Сумма расхода должна совпадать с суммой кассового документа.", 409);
        }
        if (bankTransactionId is { } bt)
        {
            var t = await (from x in db.BankTransactions.AsNoTracking() join a in db.BankAccounts on x.BankAccountId equals a.Id where x.Id == bt
                           select new { x.Kind, x.Type, x.Amount, x.ReversalId, a.BranchId }).SingleOrDefaultAsync(ct)
                ?? throw new BusinessException("Банковская строка не найдена.", 400);
            if (branches is not null && !branches.Contains(t.BranchId)) throw new BusinessException("Нет доступа к банковскому счёту.", 403);
            if (t.Kind is not ("payment" or "fee") || t.ReversalId.HasValue) throw new BusinessException("Нужен проведённый банковский платёж без сторно.", 409);
            if (t.Amount != amount) throw new BusinessException("Сумма расхода должна совпадать с суммой банковского платежа.", 409);
        }
    }
}
