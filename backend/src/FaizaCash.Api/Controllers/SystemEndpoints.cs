using FaizaDistribution.Domain;
using FaizaDistribution.Application;
using FaizaDistribution.Infrastructure;
using FaizaDistribution.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FaizaDistribution.Api;

public static partial class ApiEndpoints
{
static void MapSystem(WebApplication app, IConfiguration configuration)
{
app.MapGet("/api/backups/status", [Authorize(Roles = Admin)] async (BackupService backups, CancellationToken ct) => Results.Ok(await backups.StatusAsync(ct)));
app.MapGet("/api/backups", [Authorize(Roles = Admin)] async (BackupService backups, CancellationToken ct) => Results.Ok(await backups.ListAsync(ct)));
app.MapPost("/api/backups", [Authorize(Roles = Admin)] async (BackupService backups, HttpContext ctx, Audit audit, CancellationToken ct) => { var result = await backups.CreateAsync(ct); await audit.Add(ctx.UserId(), "backup_created", "backup", null, new { backupId = result.Id, result.SizeBytes }); return Results.Ok(result); }).RequireRateLimiting(RateLimitPolicies.Backup);
app.MapPost("/api/backups/{id}/verify", [Authorize(Roles = Admin)] async (string id, BackupService backups, HttpContext ctx, Audit audit, CancellationToken ct) => { var result = await backups.VerifyAsync(id, ct); await audit.Add(ctx.UserId(), "backup_verified", "backup", null, new { backupId = id }); return Results.Ok(result); }).RequireRateLimiting(RateLimitPolicies.Backup);
app.MapPost("/api/backups/{id}/restore-test", [Authorize(Roles = Admin)] async (string id, BackupService backups, HttpContext ctx, Audit audit, CancellationToken ct) =>
{
    var result = await backups.RestoreTestAsync(id, ct);
    await audit.Add(ctx.UserId(), "backup_restore_tested", "backup", null, new { backupId = id, result.Tables, result.Operations });
    return Results.Ok(result);
}).RequireRateLimiting(RateLimitPolicies.Backup);
app.MapGet("/health", async (CashDb db) => await db.Database.CanConnectAsync() ? Results.Ok(new { status = "ok", utc = DateTime.UtcNow }) : Results.Problem("База данных недоступна.", statusCode: 503));
}
}
