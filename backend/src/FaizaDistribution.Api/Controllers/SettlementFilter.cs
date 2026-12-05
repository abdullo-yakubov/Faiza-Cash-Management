using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Api;

/// <summary>Общий отбор задолженностей для списка, отчёта, PDF и CSV. Отменённые видны только по явному фильтру.</summary>
public sealed class SettlementFilter
{
    public long? CounterpartyId { get; set; }
    public long? BranchId { get; set; }
    public Guid? ResponsibleId { get; set; }
    public string? Direction { get; set; }
    public string? Status { get; set; }
    public string? Q { get; set; }
    public bool? OverdueOnly { get; set; }
    public DateOnly? AsOf { get; set; }

    public DateOnly Date() => AsOf ?? Local.Today;

    public IQueryable<Settlement> Apply(IQueryable<Settlement> source, long[]? branches)
    {
        var date = Date();
        if (Direction is not (null or "receivable" or "payable") || Status is not (null or "open" or "partially_paid" or "paid" or "cancelled")
            || Q?.Length > 160 || Q?.Contains('\0') == true || date == DateOnly.MinValue)
            throw new BusinessException("Некорректный фильтр отчёта по задолженностям.", 400);
        var query = source.AsNoTracking().Visible(branches).Where(x => Status == null ? x.Status != "cancelled" : x.Status == Status);
        if (CounterpartyId.HasValue) query = query.Where(x => x.CounterpartyId == CounterpartyId);
        if (BranchId.HasValue) query = query.Where(x => x.BranchId == BranchId);
        if (ResponsibleId.HasValue) query = query.Where(x => x.ResponsibleId == ResponsibleId);
        if (Direction != null) query = query.Where(x => x.Direction == Direction);
        if (OverdueOnly == true) query = query.Outstanding().Where(x => x.DueDate < date);
        if (!string.IsNullOrEmpty(Q))
            query = query.Where(x => (x.CounterpartyNameSnapshot != null && x.CounterpartyNameSnapshot.Contains(Q)) || x.Counterparty.Name.Contains(Q) || x.BasisReference.Contains(Q));
        return query;
    }
}
