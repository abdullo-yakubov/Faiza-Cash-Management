using System.Data;
using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Infrastructure;

/// <summary>
/// Согласование банковских платежей (V10) по тем же правилам, что и расходных кассовых документов:
/// уровни — <see cref="IApprovalPolicy.RequiredLevelsForPayment"/>, полномочия — лимиты согласующих, самосогласование
/// запрещено, каждый уровень — другой сотрудник. Проведение заново проверяет уровни, действующие полномочия согласующих
/// и остаток счёта (<see cref="IBankingService.Post"/> в той же транзакции) и при наличии ссылки гасит кредиторку.
/// </summary>
public sealed class PaymentRequestService(CashDb db, IBankingService banking, IApprovalPolicy policy, Audit audit)
{
    static readonly string[] ApproverRoles = ["accountant", "manager"];

    public static object View(PaymentRequest r) => new
    {
        r.Id, r.Number, r.BankAccountId, r.Date, r.Kind, r.Amount, r.Description, r.Reference, r.CounterpartyId, r.CategoryId, r.SettlementId, r.Status,
        r.RequiredApprovals, r.RejectionReason, r.BankTransactionId, r.Version, r.CreatedBy, r.CreatedAt, r.SubmittedAt, r.PostedAt
    };

    public async Task<(PaymentRequest Request, bool Created)> Create(PaymentRequestInput x, Guid actor, CancellationToken ct)
    {
        var (kind, description, reference) = Validate(x);
        var saved = await db.PaymentRequests.AsNoTracking().SingleOrDefaultAsync(r => r.CreatedBy == actor && r.RequestKey == x.RequestKey, ct);
        if (saved is not null)
            return saved.BankAccountId == x.BankAccountId && saved.Amount == x.Amount && saved.Kind == kind && saved.Date == x.Date && saved.Description == description
                && saved.Reference == reference && saved.CounterpartyId == x.CounterpartyId && saved.CategoryId == x.CategoryId && saved.SettlementId == x.SettlementId
                ? (saved, false) : throw new BusinessException("Ключ уже использован для другого запроса.", 409);
        await CheckReferences(x, ct);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var request = new PaymentRequest
        {
            Number = $"PR-{x.Date.Year}-{await Numbers.Next(db, "payment_request", x.Date.Year, ct):D6}", BankAccountId = x.BankAccountId, Date = x.Date, Kind = kind!, Amount = x.Amount,
            Description = description, Reference = reference, CounterpartyId = x.CounterpartyId, CategoryId = x.CategoryId, SettlementId = x.SettlementId, RequestKey = x.RequestKey, CreatedBy = actor
        };
        request.RequiredApprovals = await Levels(request, ct);
        db.PaymentRequests.Add(request);
        await db.SaveChangesAsync(ct);
        await audit.Add(actor, "payment_request_created", "payment_request", request.Id, new { request.Number, request.Amount, request.RequiredApprovals }, await Scope(request, ct));
        await tx.CommitAsync(ct);
        return (request, true);
    }

    /// <summary>Изменение черновика или отклонённой заявки. Изменённая заявка — снова черновик, прежние решения не засчитываются.</summary>
    public async Task<PaymentRequest> Update(long id, int version, PaymentRequestInput x, Guid actor, CancellationToken ct)
    {
        var (kind, description, reference) = Validate(x);
        await CheckReferences(x, ct);
        return await Change(id, version, actor, ct, async r =>
        {
            if (r.CreatedBy != actor) throw new BusinessException("Изменить можно только собственную заявку.", 403);
            if (r.Status is not ("draft" or "rejected")) throw new BusinessException("Изменить можно черновик или отклонённую заявку.", 409);
            if (r.BankAccountId != x.BankAccountId) throw new BusinessException("Счёт заявки не меняется. Создайте новую заявку.", 409);
            (r.Date, r.Kind, r.Amount, r.Description, r.Reference, r.CounterpartyId, r.CategoryId, r.SettlementId) = (x.Date, kind!, x.Amount, description, reference, x.CounterpartyId, x.CategoryId, x.SettlementId);
            (r.Status, r.RejectionReason, r.SubmittedAt) = ("draft", null, null);
            r.RequiredApprovals = await Levels(r, ct);
            return ("payment_request_updated", new { r.Amount, r.RequiredApprovals });
        });
    }

    public Task<PaymentRequest> Submit(long id, int version, Guid actor, CancellationToken ct) => Change(id, version, actor, ct, async r =>
    {
        if (r.CreatedBy != actor) throw new BusinessException("Отправить на согласование можно только собственную заявку.", 403);
        if (r.Status != "draft") throw new BusinessException("На согласование отправляется только черновик.", 409);
        r.RequiredApprovals = Math.Max(1, await Levels(r, ct));
        (r.Status, r.SubmittedAt) = ("pending_approval", DateTime.UtcNow);
        db.PaymentRequestDecisions.Add(new PaymentRequestDecision { PaymentRequestId = r.Id, Action = "submitted", ActorId = actor, Amount = r.Amount });
        return ("payment_request_submitted", new { r.Amount, r.RequiredApprovals });
    });

    public Task<PaymentRequest> Decide(long id, int version, bool approve, string? reason, Guid actor, IReadOnlyCollection<string> actorRoles, CancellationToken ct)
    {
        var text = reason?.Trim();
        if (!approve && (string.IsNullOrEmpty(text) || text.Length > 500)) throw new BusinessException("Укажите причину отклонения (до 500 символов).", 400);
        if (text?.Length > 500 || text?.Contains('\0') == true) throw new BusinessException("Комментарий длиннее 500 символов.", 400);
        return Change(id, version, actor, ct, async r =>
        {
            if (r.CreatedBy == actor) throw new BusinessException("Нельзя согласовать собственную заявку.", 403);
            if (!actorRoles.Any(ApproverRoles.Contains)) throw new BusinessException("Согласуют бухгалтер или руководитель.", 403);
            if (r.Status != "pending_approval") throw new BusinessException("Заявка не ожидает согласования или решение уже принято.", 409);
            if (!approve)
            {
                (r.Status, r.RejectionReason) = ("rejected", text);
                db.PaymentRequestDecisions.Add(new PaymentRequestDecision { PaymentRequestId = r.Id, Action = "rejected", ActorId = actor, Reason = text, Amount = r.Amount });
                return ("payment_request_rejected", new { r.Amount, reason = text });
            }
            if (!await policy.CanApproveAmount(actor, r.Amount, ct)) throw new BusinessException("Сумма превышает ваш лимит согласования.", 403);
            var lastSubmit = await LastSubmit(r.Id, ct);
            if (await db.PaymentRequestDecisions.AnyAsync(d => d.PaymentRequestId == r.Id && d.Id > lastSubmit && d.ActorId == actor && (d.Action == "approved" || d.Action == "approved_level"), ct))
                throw new BusinessException("Вы уже согласовали эту заявку. Нужен другой согласующий.", 409);
            var action = await ValidApprovals(r, ct) + 1 >= Math.Max(1, r.RequiredApprovals) ? "approved" : "approved_level";
            if (action == "approved") r.Status = "approved";
            db.PaymentRequestDecisions.Add(new PaymentRequestDecision { PaymentRequestId = r.Id, Action = action, ActorId = actor, Reason = text, Amount = r.Amount });
            return ("payment_request_" + action, new { r.Amount, r.RequiredApprovals });
        });
    }

    public Task<PaymentRequest> Cancel(long id, int version, string? reason, Guid actor, CancellationToken ct)
    {
        var text = FinanceLedger.Text(reason, 500, "Укажите причину отмены (до 500 символов).");
        return Change(id, version, actor, ct, r =>
        {
            if (r.Status is "posted" or "cancelled") throw new BusinessException("Проведённую или отменённую заявку отменить нельзя.", 409);
            (r.Status, r.RejectionReason) = ("cancelled", text);
            db.PaymentRequestDecisions.Add(new PaymentRequestDecision { PaymentRequestId = r.Id, Action = "cancelled", ActorId = actor, Reason = text, Amount = r.Amount });
            return Task.FromResult(("payment_request_cancelled", (object)new { reason = text }));
        });
    }

    /// <summary>Проведение: Serializable, повторная проверка уровней и полномочий, остаток счёта — в BankingService. Повтор возвращает тот же результат.</summary>
    public async Task<PaymentRequest> Post(long id, int version, Guid actor, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var r = await Lock(id, ct);
        if (r.Status == "posted") return r;
        if (r.Version != version) throw new BusinessException("Заявка изменена другим пользователем. Обновите её.", 409);
        var levels = await Levels(r, ct);
        if (levels > 0 && r.Status != "approved") throw new BusinessException("Платёж требует согласования бухгалтера или руководителя.", 409);
        if (levels == 0 && r.Status is not ("approved" or "draft")) throw new BusinessException("Провести можно черновик без согласования или согласованную заявку.", 409);
        if (levels > 0 && await ValidApprovals(r, ct) < Math.Max(levels, r.RequiredApprovals))
            throw new BusinessException("Заявке нужно дополнительное согласование: правила или полномочия согласующих изменились. Отправьте её снова.", 409);
        var posted = await banking.Post(new BankTransactionInput(r.BankAccountId, r.Date, r.Kind, r.Amount, r.Description, r.Reference, r.CounterpartyId, r.CategoryId, r.PostingKey), actor, ct);
        (r.Status, r.BankTransactionId, r.PostedAt) = ("posted", posted.Value.Id, DateTime.UtcNow);
        r.Version++;
        db.PaymentRequestDecisions.Add(new PaymentRequestDecision { PaymentRequestId = r.Id, Action = "posted", ActorId = actor, Amount = r.Amount });
        await db.SaveChangesAsync(ct);
        if (r.SettlementId is { } settlementId)
        {
            var bank = await db.BankTransactions.FromSqlInterpolated($"SELECT * FROM \"BankTransactions\" WHERE \"Id\"={posted.Value.Id} FOR UPDATE").SingleAsync(ct);
            var settlement = await db.Settlements.FromSqlInterpolated($"SELECT * FROM \"Settlements\" WHERE \"Id\"={settlementId} FOR UPDATE").SingleAsync(ct);
            await BankAllocations.Allocate(db, audit, settlement, bank, r.Amount, actor, ct);
        }
        await audit.Add(actor, "payment_request_posted", "payment_request", r.Id, new { r.Number, r.Amount, r.BankTransactionId, r.SettlementId }, await Scope(r, ct));
        await tx.CommitAsync(ct);
        return r;
    }

    /// <summary>Нужно ли согласование для прямого платежа (POST /bank-transactions); крупные платежи идут через заявку.</summary>
    public async Task<int> LevelsForDirect(long accountId, Guid author, long? categoryId, decimal amount, CancellationToken ct) =>
        await policy.RequiredLevelsForPayment(author, await db.BankAccounts.Where(a => a.Id == accountId).Select(a => a.BranchId).SingleAsync(ct), categoryId, amount, ct);

    async Task<PaymentRequest> Change(long id, int version, Guid actor, CancellationToken ct, Func<PaymentRequest, Task<(string Action, object Data)>> work)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var r = await Lock(id, ct);
        if (r.Version != version) throw new BusinessException("Заявка изменена другим пользователем. Обновите её.", 409);
        var (action, data) = await work(r);
        r.Version++;
        await db.SaveChangesAsync(ct);
        await audit.Add(actor, action, "payment_request", r.Id, data, await Scope(r, ct));
        await tx.CommitAsync(ct);
        return r;
    }

    /// <summary>Согласования после последней отправки, сумма совпадает; согласующий всё ещё активен, с ролью и доступом к филиалу счёта.</summary>
    async Task<int> ValidApprovals(PaymentRequest r, CancellationToken ct)
    {
        var lastSubmit = await LastSubmit(r.Id, ct);
        var actors = await db.PaymentRequestDecisions.Where(d => d.PaymentRequestId == r.Id && d.Id > lastSubmit && (d.Action == "approved" || d.Action == "approved_level") && d.Amount == r.Amount && d.ActorId != r.CreatedBy)
            .Select(d => d.ActorId).Distinct().ToListAsync(ct);
        if (actors.Count == 0) return 0;
        var branch = await db.BankAccounts.Where(a => a.Id == r.BankAccountId).Select(a => a.BranchId).SingleAsync(ct);
        return await db.Users.Where(u => actors.Contains(u.Id) && u.Active
                && db.UserRoles.Any(x => x.UserId == u.Id && ApproverRoles.Contains(x.Role.Code))
                && (db.UserRoles.Any(x => x.UserId == u.Id && x.Role.Code == "admin") || db.CashAccess.Any(a => a.UserId == u.Id && db.Cashboxes.Any(c => c.Id == a.CashboxId && c.BranchId == branch))))
            .CountAsync(ct);
    }

    async Task<long> LastSubmit(long id, CancellationToken ct) =>
        await db.PaymentRequestDecisions.Where(d => d.PaymentRequestId == id && d.Action == "submitted").MaxAsync(d => (long?)d.Id, ct) ?? 0;

    async Task<int> Levels(PaymentRequest r, CancellationToken ct) => await LevelsForDirect(r.BankAccountId, r.CreatedBy, r.CategoryId, r.Amount, ct);

    async Task<AuditScope> Scope(PaymentRequest r, CancellationToken ct) => new(BranchId: await db.BankAccounts.Where(a => a.Id == r.BankAccountId).Select(a => a.BranchId).SingleAsync(ct));

    async Task<PaymentRequest> Lock(long id, CancellationToken ct) =>
        await db.PaymentRequests.FromSqlInterpolated($"SELECT * FROM \"PaymentRequests\" WHERE \"Id\"={id} FOR UPDATE").SingleOrDefaultAsync(ct)
        ?? throw new BusinessException("Заявка не найдена.", 404);

    static (string? Kind, string Description, string? Reference) Validate(PaymentRequestInput x)
    {
        var kind = x.Kind?.Trim().ToLowerInvariant();
        if (kind is not ("payment" or "fee") || !Money.IsValid(x.Amount) || x.RequestKey == Guid.Empty || x.Date == DateOnly.MinValue || x.Date > BusinessClock.Today.AddDays(90))
            throw new BusinessException("Проверьте вид (payment или fee), дату, сумму и ключ запроса.", 400);
        var description = FinanceLedger.Text(x.Description, 500, "Укажите назначение платежа (до 500 символов).");
        var reference = string.IsNullOrWhiteSpace(x.Reference) ? null : FinanceLedger.Text(x.Reference, 120, "Номер документа — до 120 символов.");
        return (kind, description, reference);
    }

    async Task CheckReferences(PaymentRequestInput x, CancellationToken ct)
    {
        if (!await db.BankAccounts.AnyAsync(a => a.Id == x.BankAccountId && a.Active, ct)) throw new BusinessException("Банковский счёт не найден или закрыт.", 400);
        if (x.CounterpartyId.HasValue && !await db.Counterparties.AnyAsync(c => c.Id == x.CounterpartyId && c.Active, ct)) throw new BusinessException("Контрагент не найден.", 400);
        if (x.CategoryId.HasValue && !await db.Categories.AnyAsync(c => c.Id == x.CategoryId && c.Active && c.Type == "expense", ct)) throw new BusinessException("Укажите активную категорию расходов.", 400);
        if (x.SettlementId is { } s && !await db.Settlements.AnyAsync(z => z.Id == s && z.Direction == "payable" && z.CounterpartyId == x.CounterpartyId && (z.Status == "open" || z.Status == "partially_paid") && x.Amount <= z.TotalAmount - z.PaidAmount, ct))
            throw new BusinessException("Кредиторская задолженность не найдена, другого контрагента или меньше суммы платежа.", 400);
    }
}
