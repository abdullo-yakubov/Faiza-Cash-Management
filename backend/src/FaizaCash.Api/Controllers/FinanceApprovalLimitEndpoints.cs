using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using FaizaDistribution.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Api;

// Настройка согласования: правила-требования (сколько согласующих нужно расходу) и лимиты полномочий согласующих.
// Правила настраивает администратор; изменение не трогает уже согласованные документы, но проведение перепроверяет уровни.
public static partial class ApiEndpoints
{
    static void MapApprovalLimits(WebApplication app)
    {
        app.MapGet("/api/approval-limits", [Authorize(Roles = Admin + "," + Accountant + "," + Manager + "," + Auditor)] async (CashDb db, HttpContext ctx) =>
            Results.Ok(await db.ApprovalLimits.AsNoTracking().OrderBy(x => x.Kind).ThenBy(x => x.Scope).ThenBy(x => x.Threshold)
                .Select(x => new { x.Id, x.Kind, x.Scope, x.Role, x.UserId, x.BranchId, x.CategoryId, x.Threshold, x.Levels, x.Active, x.CreatedAt }).ToListAsync(ctx.RequestAborted)));

        app.MapPost("/api/approval-limits", [Authorize(Roles = Admin)] async (ApprovalLimitInput x, CashDb db, Audit audit, HttpContext ctx) =>
        {
            var kind = x.Kind?.Trim().ToLowerInvariant();
            var scope = x.Scope?.Trim().ToLowerInvariant();
            var levels = kind == ApprovalPolicyRules.Authority ? 1 : x.Levels;
            if (ApprovalPolicyRules.Validate(kind, scope, x.Role, x.UserId, x.BranchId, x.CategoryId, x.Threshold, levels) is { } error) return Results.Problem(error, statusCode: 400);
            if (x.UserId.HasValue && !await db.Users.AnyAsync(u => u.Id == x.UserId && u.Active, ctx.RequestAborted)) return Results.Problem("Сотрудник не найден.", statusCode: 400);
            if (x.BranchId.HasValue && !await db.Branches.AnyAsync(b => b.Id == x.BranchId, ctx.RequestAborted)) return Results.Problem("Филиал не найден.", statusCode: 400);
            if (x.CategoryId.HasValue && !await db.Categories.AnyAsync(c => c.Id == x.CategoryId && c.Type == "expense", ctx.RequestAborted)) return Results.Problem("Укажите категорию расходов.", statusCode: 400);
            var rule = new ApprovalLimit { Kind = kind!, Scope = scope!, Role = x.Role, UserId = x.UserId, BranchId = x.BranchId, CategoryId = x.CategoryId, Threshold = x.Threshold, Levels = levels, CreatedBy = ctx.UserId() };
            db.ApprovalLimits.Add(rule);
            await db.SaveChangesAsync(ctx.RequestAborted);
            await audit.Add(ctx.UserId(), "approval_limit_created", "approval_limit", rule.Id, new { rule.Kind, rule.Scope, rule.Role, rule.UserId, rule.BranchId, rule.CategoryId, rule.Threshold, rule.Levels });
            return Results.Created($"/api/approval-limits/{rule.Id}", new { rule.Id, rule.Kind, rule.Scope, rule.Role, rule.UserId, rule.BranchId, rule.CategoryId, rule.Threshold, rule.Levels, rule.Active });
        });

        // Правило не удаляется (история решений должна объясняться), а отключается.
        app.MapPost("/api/approval-limits/{id:long}/deactivate", [Authorize(Roles = Admin)] async (long id, CashDb db, Audit audit, HttpContext ctx) =>
        {
            var rule = await db.ApprovalLimits.SingleOrDefaultAsync(x => x.Id == id, ctx.RequestAborted);
            if (rule is null) return Results.NotFound();
            if (!rule.Active) return Results.NoContent();
            rule.Active = false;
            await db.SaveChangesAsync(ctx.RequestAborted);
            await audit.Add(ctx.UserId(), "approval_limit_deactivated", "approval_limit", id, new { rule.Kind, rule.Scope, rule.Threshold });
            return Results.NoContent();
        });
    }
}
