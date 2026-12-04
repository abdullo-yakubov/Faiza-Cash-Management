using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Infrastructure;

/// <summary>Общие шаги при создании кассовых документов, нужные нескольким сценариям.</summary>
public static class DocumentSupport
{
    /// <summary>Фиксирует названия организации, кассы, категории и контрагента на момент документа.</summary>
    public static async Task CaptureSnapshot(CashDb db, CashOperation operation, CancellationToken cancellationToken)
    {
        var box = await db.Cashboxes.AsNoTracking().SingleAsync(x => x.Id == operation.CashboxId, cancellationToken);
        var category = await db.Categories.AsNoTracking().SingleAsync(x => x.Id == operation.CategoryId, cancellationToken);
        var organization = await db.Organizations.AsNoTracking().SingleAsync(cancellationToken);
        operation.OrganizationNameSnapshot = organization.Name;
        operation.CashboxNameSnapshot = box.Name;
        operation.CashboxCodeSnapshot = box.Code;
        operation.CategoryNameSnapshot = category.Name;
        operation.CounterpartyNameSnapshot = operation.CounterpartyId.HasValue
            ? await db.Counterparties.AsNoTracking().Where(x => x.Id == operation.CounterpartyId).Select(x => x.Name).SingleAsync(cancellationToken)
            : null;
    }

    /// <summary>
    /// V10: документ — сторона внесения/снятия наличных или перемещения денег. Такие документы не сторнируются отдельно,
    /// иначе вторая сторона (банк или касса-получатель) осталась бы без пары.
    /// </summary>
    public static async Task<bool> IsLinkedFinanceDocument(CashDb db, long operationId, CancellationToken cancellationToken) =>
        await db.CashBankMovements.AnyAsync(x => x.OperationId == operationId, cancellationToken)
        || await db.CashTransits.AnyAsync(x => x.DispatchOperationId == operationId || x.ReceiveOperationId == operationId || x.ReturnOperationId == operationId, cancellationToken);

    /// <summary>Системная категория (например, «Межкассовые переводы»); создаётся при первом обращении.</summary>
    public static async Task<long> SystemCategoryId(CashDb db, string type, string name, CancellationToken cancellationToken)
    {
        var category = await db.Categories.Where(c => c.Type == type && c.Name == name).OrderBy(c => c.Id).FirstOrDefaultAsync(cancellationToken);
        if (category is null)
        {
            category = new Category { Type = type, Name = name };
            db.Categories.Add(category);
            await db.SaveChangesAsync(cancellationToken);
        }
        return category.Id;
    }
}
