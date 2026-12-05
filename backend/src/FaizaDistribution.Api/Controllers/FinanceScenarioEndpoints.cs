using System.Text.RegularExpressions;
using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using FaizaDistribution.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Api;

// Сценарное финансовое планирование (M14, V10.1). Сценарий применяет коэффициенты к плановым платежам и ожидаемым
// погашениям задолженности поверх фактического остатка. Ничего не проводит и не меняет остатки и долги.
public static partial class ApiEndpoints
{
    sealed record ForecastBasis(DateOnly Today, string Currency, decimal Cash, decimal Bank, decimal InTransit,
        List<PlannedPayment> Planned, List<Settlement> Debts, List<ForecastItem> Items);

    /// <summary>
    /// Основа прогноза: фактический остаток доступных касс и счетов в валюте организации (IBalanceService, IBankingService),
    /// плановые платежи, непогашенные задолженности и деньги в пути — в пределах филиалов сотрудника.
    /// </summary>
    static async Task<ForecastBasis> ForecastBasisAsync(long? branchId, HttpContext ctx, CashDb db, ICashboxAccess access, IBalanceService balances, IBankingService banking)
    {
        var ct = ctx.RequestAborted;
        var branches = await BranchScope.Allowed(ctx, db, access);
        if (branchId.HasValue) await RequireBranch(branchId, ctx, db, access);
        var today = Local.Today;
        var org = await db.Organizations.AsNoTracking().SingleAsync(ct);
        var allowedBoxes = await access.AllowedCashboxes(ctx.UserId(), ct);
        var boxes = await db.Cashboxes.AsNoTracking().Where(c => allowedBoxes.Contains(c.Id) && c.Currency.Code == org.Currency && (!branchId.HasValue || c.BranchId == branchId)).Select(c => c.Id).ToListAsync(ct);
        var accounts = await (await VisibleAccounts(ctx, db, access)).Where(a => a.Currency.Code == org.Currency && (!branchId.HasValue || a.BranchId == branchId)).Select(a => a.Id).ToListAsync(ct);
        var cash = (await balances.AtAsync(boxes, today, ct)).Values.Sum();
        var bank = (await banking.Balances(accounts, today, ct)).Values.Sum();
        var inTransit = await db.CashTransits.AsNoTracking().Where(t => t.Status == TransitRules.InTransit && boxes.Contains(t.SourceCashboxId)).SumAsync(t => (decimal?)t.Amount, ct) ?? 0m;
        bool InScope(long? b) => branchId.HasValue ? b == branchId : branches is null || b is null || branches.Contains(b.Value);
        var planned = (await db.PlannedPayments.AsNoTracking().Where(p => p.Status == "planned").ToListAsync(ct)).Where(p => InScope(p.BranchId)).ToList();
        var plannedSettlements = planned.Where(p => p.SettlementId.HasValue).Select(p => p.SettlementId!.Value).ToHashSet();
        var debts = (await db.Settlements.AsNoTracking().Outstanding().ToListAsync(ct)).Where(s => InScope(s.BranchId) && !plannedSettlements.Contains(s.Id)).ToList();
        var items = planned.Select(p => new ForecastItem(p.Date, p.Direction == "inflow" ? p.Amount : 0, p.Direction == "outflow" ? p.Amount : 0, "planned"))
            .Concat(debts.Select(s => new ForecastItem(s.DueDate, s.Direction == "receivable" ? s.TotalAmount - s.PaidAmount : 0, s.Direction == "payable" ? s.TotalAmount - s.PaidAmount : 0, "settlement")))
            .Concat(inTransit > 0 ? [new ForecastItem(today, inTransit, 0, "in_transit")] : []).ToList();
        return new ForecastBasis(today, org.Currency, cash, bank, inTransit, planned, debts, items);
    }

    // Коэффициенты отдаются строкой с четырьмя знаками: общий сериализатор decimal округляет суммы до копеек.
    static string Factor(decimal value) => value.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture);

    static object ScenarioView(BudgetScenario x) => new { x.Id, x.Code, x.Name, inflowFactor = Factor(x.InflowFactor), outflowFactor = Factor(x.OutflowFactor), x.Note, x.Active, x.UpdatedAt };

    static object Projection(BudgetScenario scenario, ForecastBasis basis, int days)
    {
        var items = ForecastRules.Scale(basis.Items, scenario.InflowFactor, scenario.OutflowFactor);
        var plan = ForecastRules.Build(basis.Cash + basis.Bank, basis.Today, days, items);
        return new
        {
            scenario = ScenarioView(scenario),
            inflow = plan.Sum(d => d.Inflow), outflow = plan.Sum(d => d.Outflow),
            opening = basis.Cash + basis.Bank, closing = plan[^1].Balance, minimum = plan.Min(d => d.Balance),
            firstGap = plan.FirstOrDefault(d => d.Gap)?.Date, gapDays = plan.Count(d => d.Gap),
            days = plan
        };
    }

    static (string Name, string? Note) ScenarioText(BudgetScenarioInput x)
    {
        if (string.IsNullOrWhiteSpace(x.Name) || x.Name.Trim().Length > 120 || x.Name.Contains('\0')) throw new BusinessException("Укажите название сценария (до 120 символов).", 400);
        var note = string.IsNullOrWhiteSpace(x.Note) ? null : x.Note.Trim();
        if (note is { Length: > 500 } || note?.Contains('\0') == true) throw new BusinessException("Комментарий — до 500 символов.", 400);
        if (x.InflowFactor is < 0 or > 5 || x.OutflowFactor is < 0 or > 5 || decimal.Round(x.InflowFactor, 4) != x.InflowFactor || decimal.Round(x.OutflowFactor, 4) != x.OutflowFactor)
            throw new BusinessException("Коэффициенты — от 0 до 5, не более четырёх знаков после запятой.", 400);
        return (x.Name.Trim(), note);
    }

    static void MapScenarios(WebApplication app)
    {
        var g = app.MapGroup("/api/finance/scenarios");

        g.MapGet("", [Authorize(Roles = FinanceReaders)] async (CashDb db, CancellationToken ct) =>
            Results.Ok((await db.BudgetScenarios.AsNoTracking().OrderBy(x => x.Id).ToListAsync(ct)).Select(ScenarioView)));

        g.MapPost("", [Authorize(Roles = FinanceWriters + "," + Manager)] async (BudgetScenarioInput x, HttpContext ctx, CashDb db, Audit audit) =>
        {
            var code = x.Code?.Trim().ToLowerInvariant() ?? "";
            if (!Regex.IsMatch(code, "^[a-z0-9_-]{1,30}$")) throw new BusinessException("Код сценария — латиница, цифры, «-», «_» (до 30 символов).", 400);
            var (name, note) = ScenarioText(x);
            if (await db.BudgetScenarios.AnyAsync(s => s.Code == code, ctx.RequestAborted)) throw new BusinessException("Сценарий с таким кодом уже есть.", 409);
            await using var tx = await db.Database.BeginTransactionAsync(ctx.RequestAborted);
            var row = new BudgetScenario { Code = code, Name = name, Note = note, InflowFactor = x.InflowFactor, OutflowFactor = x.OutflowFactor, UpdatedBy = ctx.UserId() };
            db.BudgetScenarios.Add(row);
            await db.SaveChangesAsync(ctx.RequestAborted);
            await audit.Add(ctx.UserId(), "scenario_created", "budget_scenario", row.Id, new { row.Code, row.InflowFactor, row.OutflowFactor });
            await tx.CommitAsync(ctx.RequestAborted);
            return Results.Created($"/api/finance/scenarios/{row.Id}", ScenarioView(row));
        });

        g.MapPut("/{id:long}", [Authorize(Roles = FinanceWriters + "," + Manager)] async (long id, BudgetScenarioInput x, HttpContext ctx, CashDb db, Audit audit) =>
        {
            var (name, note) = ScenarioText(x);
            await using var tx = await db.Database.BeginTransactionAsync(ctx.RequestAborted);
            var row = await db.BudgetScenarios.SingleOrDefaultAsync(s => s.Id == id, ctx.RequestAborted);
            if (row is null) return Results.NotFound();
            var before = new { row.InflowFactor, row.OutflowFactor };
            (row.Name, row.Note, row.InflowFactor, row.OutflowFactor, row.UpdatedBy, row.UpdatedAt) = (name, note, x.InflowFactor, x.OutflowFactor, ctx.UserId(), DateTime.UtcNow);
            await db.SaveChangesAsync(ctx.RequestAborted);
            await audit.Add(ctx.UserId(), "scenario_updated", "budget_scenario", row.Id, new { row.Code, before, after = new { row.InflowFactor, row.OutflowFactor } });
            await tx.CommitAsync(ctx.RequestAborted);
            return Results.Ok(ScenarioView(row));
        });

        g.MapGet("/{id:long}/projection", [Authorize(Roles = FinanceReaders)] async (long id, int? days, long? branchId, HttpContext ctx, CashDb db, ICashboxAccess access, IBalanceService balances, IBankingService banking) =>
        {
            var scenario = await db.BudgetScenarios.AsNoTracking().SingleOrDefaultAsync(s => s.Id == id, ctx.RequestAborted);
            if (scenario is null) return Results.NotFound();
            var basis = await ForecastBasisAsync(branchId, ctx, db, access, balances, banking);
            return Results.Ok(new { kind = "scenario", note = "Сценарный прогноз, а не фактический остаток.", currency = basis.Currency, projection = Projection(scenario, basis, Math.Clamp(days ?? 30, 1, 366)) });
        });

        // Сравнение сценариев на одной основе прогноза: итоговый и минимальный остаток, первый день разрыва.
        g.MapGet("/compare", [Authorize(Roles = FinanceReaders)] async (int? days, long? branchId, HttpContext ctx, CashDb db, ICashboxAccess access, IBalanceService balances, IBankingService banking) =>
        {
            var basis = await ForecastBasisAsync(branchId, ctx, db, access, balances, banking);
            var scenarios = await db.BudgetScenarios.AsNoTracking().Where(s => s.Active).OrderBy(s => s.Id).ToListAsync(ctx.RequestAborted);
            var horizon = Math.Clamp(days ?? 30, 1, 366);
            return Results.Ok(new
            {
                kind = "scenario-comparison", note = "Сценарный прогноз, а не фактический остаток.", currency = basis.Currency,
                actual = new { basis.Cash, basis.Bank, total = basis.Cash + basis.Bank, date = basis.Today },
                scenarios = scenarios.Select(s => Projection(s, basis, horizon))
            });
        });
    }
}
