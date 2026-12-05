using System.Data;
using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Infrastructure.Services.Distribution;

/// <summary>
/// Маркетинг V10: кампании (акции, дегустации, мерчендайзинг, продвижение брендов, реклама), их бюджет (план) и расходы
/// (факт). Расход ссылается ровно на один финансовый документ: проведённый РКО, банковский платёж или кредиторскую
/// задолженность перед партнёром по договору кампании, созданную через <see cref="ISettlementService"/>.
/// Эффективность считается только по подтверждённым доставкам и описанной методике (<see cref="CampaignRules"/>).
/// </summary>
public sealed class MarketingService(CashDb db, ICashboxAccess access, ISettlementService settlements, Audit audit)
{
    public const string Module = "marketing";
    static readonly string[] Kinds = ["promotion", "tasting", "merchandising", "brand_promotion", "advertising"];

    public static object View(MarketingCampaign c) => new
    {
        c.Id, c.Number, c.Name, c.Kind, c.BrandId, c.BranchId, c.CounterpartyId, c.ContractReference, c.StartDate, c.EndDate, c.Budget, c.Status, c.Note, c.CreatedAt
    };
    public static object View(MarketingExpense e) => new { e.Id, e.CampaignId, e.Date, e.Amount, e.Description, e.OperationId, e.BankTransactionId, e.SettlementId, e.CreatedAt };

    public async Task<(MarketingCampaign Campaign, bool Created)> Create(MarketingCampaignInput x, Guid actor, long[]? branches, CancellationToken ct)
    {
        var name = DistributionText.Required(x.Name, 200, "Укажите название кампании (до 200 символов).");
        var kind = x.Kind?.Trim().ToLowerInvariant() ?? "";
        if (!Kinds.Contains(kind)) throw new BusinessException("Вид кампании: promotion, tasting, merchandising, brand_promotion или advertising.", 400);
        if (x.RequestKey == Guid.Empty || x.StartDate == DateOnly.MinValue || x.EndDate < x.StartDate || x.EndDate.DayNumber - x.StartDate.DayNumber > 366 || !Money.IsValidBalance(x.Budget))
            throw new BusinessException("Проверьте период (до года), бюджет и ключ запроса.", 400);
        var contract = DistributionText.Optional(x.ContractReference, 120);
        var note = DistributionText.Optional(x.Note, 500);
        var saved = await db.MarketingCampaigns.AsNoTracking().SingleOrDefaultAsync(c => c.CreatedBy == actor && c.RequestKey == x.RequestKey, ct);
        if (saved is not null)
            return saved.Name == name && saved.Kind == kind && saved.StartDate == x.StartDate && saved.EndDate == x.EndDate && saved.Budget == x.Budget
                ? (saved, false) : throw new BusinessException("Ключ уже использован для другого запроса.", 409);
        // Сотрудник с ограниченным набором филиалов создаёт только кампании своих филиалов.
        if (branches is not null && (x.BranchId is null || !branches.Contains(x.BranchId.Value))) throw new BusinessException("Нет доступа к филиалу.", 403);
        if (x.BranchId is { } branch && !await db.Branches.AnyAsync(b => b.Id == branch && b.Active, ct)) throw new BusinessException("Филиал не найден.", 400);
        if (x.BrandId is { } brand && !await db.Set<Brand>().AnyAsync(b => b.Id == brand && b.Active, ct)) throw new BusinessException("Бренд не найден.", 400);
        if (x.CounterpartyId is { } party && !await db.Counterparties.AnyAsync(c => c.Id == party && c.Active, ct)) throw new BusinessException("Партнёр не найден.", 400);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var campaign = new MarketingCampaign
        {
            Number = $"MKT-{x.StartDate.Year}-{await Numbers.Next(db, "dist:campaign", x.StartDate.Year, ct):D6}", Name = name, Kind = kind, BrandId = x.BrandId, BranchId = x.BranchId,
            CounterpartyId = x.CounterpartyId, ContractReference = contract, StartDate = x.StartDate, EndDate = x.EndDate, Budget = x.Budget, Note = note, RequestKey = x.RequestKey, CreatedBy = actor
        };
        db.MarketingCampaigns.Add(campaign);
        await db.SaveChangesAsync(ct);
        await audit.Add(actor, "campaign_created", "campaign", campaign.Id, new { campaign.Number, campaign.Kind, campaign.Budget }, new AuditScope(BranchId: campaign.BranchId));
        await tx.CommitAsync(ct);
        return (campaign, true);
    }

    public async Task<MarketingCampaign> ChangeStatus(long id, CampaignStatusInput x, Guid actor, long[]? branches, CancellationToken ct)
    {
        var target = x.Status?.Trim().ToLowerInvariant() ?? "";
        var note = DistributionText.Optional(x.Note, 500);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var campaign = await Lock(id, branches, ct);
        DocumentStates.Require("campaign", campaign.Status, target);
        if (target == "cancelled" && await db.MarketingExpenses.AnyAsync(e => e.CampaignId == id, ct)) throw new BusinessException("У кампании есть расходы: её можно только завершить.", 409);
        campaign.Status = target;
        if (note is not null) campaign.Note = note;
        await db.SaveChangesAsync(ct);
        await audit.Add(actor, "campaign_" + target, "campaign", id, new { campaign.Number, note }, new AuditScope(BranchId: campaign.BranchId));
        await tx.CommitAsync(ct);
        return campaign;
    }

    public async Task<(MarketingExpense Expense, bool Created)> AddExpense(long campaignId, MarketingExpenseInput x, Guid actor, long[]? branches, DateOnly today, CancellationToken ct)
    {
        var description = DistributionText.Required(x.Description, 500, "Укажите назначение расхода (до 500 символов).");
        if (x.RequestKey == Guid.Empty || x.Date == DateOnly.MinValue || x.Date > today || !Money.IsValid(x.Amount)) throw new BusinessException("Проверьте дату, сумму и ключ запроса.", 400);
        var links = (x.OperationId.HasValue ? 1 : 0) + (x.BankTransactionId.HasValue ? 1 : 0) + (x.PayableDueDate.HasValue ? 1 : 0);
        if (links != 1) throw new BusinessException("Укажите ровно одно основание: кассовый документ, банковский платёж или срок оплаты партнёру.", 400);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var campaign = await Lock(campaignId, branches, ct);
        var saved = await db.MarketingExpenses.AsNoTracking().SingleOrDefaultAsync(e => e.CreatedBy == actor && e.RequestKey == x.RequestKey, ct);
        if (saved is not null)
            return saved.CampaignId == campaignId && saved.Amount == x.Amount && saved.Date == x.Date ? (saved, false) : throw new BusinessException("Ключ уже использован для другого запроса.", 409);
        if (campaign.Status is not ("planned" or "active" or "completed")) throw new BusinessException("Кампания отменена.", 409);
        await PaymentLink.Require(db, access, actor, branches, x.OperationId, x.BankTransactionId, x.Amount, ct);
        var expense = new MarketingExpense
        {
            CampaignId = campaignId, Date = x.Date, Amount = x.Amount, Description = description, OperationId = x.OperationId, BankTransactionId = x.BankTransactionId,
            RequestKey = x.RequestKey, CreatedBy = actor
        };
        if (x.PayableDueDate is { } due)
        {
            if (campaign.CounterpartyId is not { } partner) throw new BusinessException("У кампании не указан партнёр по договору.", 400);
            // Id расхода берётся из его последовательности заранее: долг ссылается на расход как на документ-источник,
            // а расход — на долг, и обе записи создаются в одной транзакции.
            expense.Id = (await db.Database.SqlQuery<long>($"""SELECT nextval(pg_get_serial_sequence('"DistMarketingExpenses"', 'Id')) AS "Value" """).ToListAsync(ct)).Single();
            expense.SettlementId = await settlements.CreatePayable(new SettlementSource(Module, "external", expense.Id,
                $"{campaign.Number}{(campaign.ContractReference is null ? "" : " / " + campaign.ContractReference)}", partner, campaign.BranchId, x.Amount, due, actor), ct);
        }
        db.MarketingExpenses.Add(expense);
        await db.SaveChangesAsync(ct);
        var spent = await db.MarketingExpenses.Where(e => e.CampaignId == campaignId).SumAsync(e => e.Amount, ct);
        await audit.Add(actor, "campaign_expense_created", "campaign", campaignId, new { expense.Id, expense.Amount, expense.OperationId, expense.BankTransactionId, expense.SettlementId, spent, campaign.Budget },
            new AuditScope(BranchId: campaign.BranchId));
        await tx.CommitAsync(ct);
        return (expense, true);
    }

    /// <summary>
    /// План-факт и эффект кампании. Продажи — подтверждённые доставки товаров бренда за вычетом возвратов, по дате отгрузки,
    /// в филиале кампании (если задан). Базовый период — такой же длины непосредственно перед кампанией.
    /// </summary>
    public async Task<object> Effect(long id, long[]? branches, CancellationToken ct)
    {
        var campaign = await db.MarketingCampaigns.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, ct) ?? throw new BusinessException("Кампания не найдена.", 404);
        if (branches is not null && campaign.BranchId is { } b && !branches.Contains(b)) throw new BusinessException("Кампания не найдена.", 404);
        var spent = await db.MarketingExpenses.Where(e => e.CampaignId == id).SumAsync(e => (decimal?)e.Amount, ct) ?? 0m;
        var plan = new { budget = campaign.Budget, spent, remaining = campaign.Budget - spent, overBudget = spent > campaign.Budget };
        if (campaign.BrandId is null)
            return new { campaign = View(campaign), plan, effect = new CampaignEffect(false, CampaignRules.Method, 0, 0, null, spent, null, "Кампания не привязана к бренду: продажи нельзя отнести к ней.") };
        var length = campaign.EndDate.DayNumber - campaign.StartDate.DayNumber + 1;
        var baselineStart = campaign.StartDate.AddDays(-length);
        var (campaignSales, _) = await BrandSales(campaign, campaign.StartDate, campaign.EndDate, ct);
        var (baselineSales, baselineDeliveries) = await BrandSales(campaign, baselineStart, campaign.StartDate.AddDays(-1), ct);
        var effect = CampaignRules.Evaluate(campaignSales, baselineSales, baselineDeliveries, spent, campaign.Status == "completed");
        return new { campaign = View(campaign), plan, period = new { campaign.StartDate, campaign.EndDate, baselineFrom = baselineStart, baselineTo = campaign.StartDate.AddDays(-1) }, effect };
    }

    async Task<(decimal Sales, int Deliveries)> BrandSales(MarketingCampaign c, DateOnly start, DateOnly end, CancellationToken ct)
    {
        var lines = from l in db.ShipmentLines
                    join s in db.Shipments on l.ShipmentId equals s.Id
                    join p in db.Set<Product>() on l.ProductId equals p.Id
                    join w in db.Set<Warehouse>() on s.WarehouseId equals w.Id
                    where s.Status == "delivered" && s.Date >= start && s.Date <= end && p.BrandId == c.BrandId && (c.BranchId == null || w.BranchId == c.BranchId)
                    select new { l.Id, l.ShipmentId, l.Amount };
        var gross = await lines.SumAsync(l => (decimal?)l.Amount, ct) ?? 0m;
        var returned = await db.Set<CustomerReturnLine>().Where(r => lines.Select(l => l.Id).Contains(r.ShipmentLineId)).SumAsync(r => (decimal?)r.Amount, ct) ?? 0m;
        var deliveries = await lines.Select(l => l.ShipmentId).Distinct().CountAsync(ct);
        return (gross - returned, deliveries);
    }

    async Task<MarketingCampaign> Lock(long id, long[]? branches, CancellationToken ct)
    {
        var campaign = await db.MarketingCampaigns.FromSqlInterpolated($"""SELECT * FROM "DistMarketingCampaigns" WHERE "Id" = {id} FOR UPDATE""").SingleOrDefaultAsync(ct)
            ?? throw new BusinessException("Кампания не найдена.", 404);
        if (branches is not null && (campaign.BranchId is null || !branches.Contains(campaign.BranchId.Value))) throw new BusinessException("Кампания не найдена.", 404);
        return campaign;
    }
}
