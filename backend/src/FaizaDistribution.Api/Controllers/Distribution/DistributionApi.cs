using System.Text.RegularExpressions;
using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using FaizaDistribution.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Api;

/// <summary>
/// Модуль V10 «Дистрибуция» (AGENT 03): каталог, партнёры, склады, остатки, складские документы.
/// Маршруты /api/distribution/*. Чтение — admin, accountant, manager, auditor; запись — admin, manager.
/// Видимость складов и документов ограничена филиалами сотрудника (BranchScope).
/// </summary>
public static partial class DistributionApi
{
    internal const string Readers = "admin,accountant,manager,auditor", Writers = "admin,manager";

    public static void MapDistributionApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/distribution");
        MapCatalog(api);
        MapPartners(api);
        MapWarehouses(api);
        MapStock(api);
        MapProcurement(api);
        MapSales(api);
        MapLogistics(api);
        MapMarketing(api);
    }

    internal static string Name(string? value, int max = 160)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > max || value.Contains('\0'))
            throw new BusinessException($"Укажите название длиной от 1 до {max} символов.", 400);
        return Regex.Replace(value.Trim(), @"\s+", " ");
    }

    internal static string Code(string? value, int max = 30)
    {
        var code = value?.Trim().ToUpperInvariant() ?? "";
        if (!Regex.IsMatch(code, $"^[A-Z0-9А-ЯЁ._-]{{1,{max}}}$")) throw new BusinessException("Код: буквы, цифры, точка, дефис, подчёркивание.", 400);
        return code;
    }

    internal static string? Optional(string? value, int max)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text)) return null;
        if (text.Length > max || text.Contains('\0')) throw new BusinessException("Слишком длинное или некорректное значение.", 400);
        return text;
    }

    /// <summary>Сериализует создание записей с одинаковым ключом уникальности до конца транзакции.</summary>
    internal static Task Lock(CashDb db, string key, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key},0))", ct);

    internal static Task<long[]?> Branches(HttpContext ctx, CashDb db) =>
        BranchScope.Allowed(ctx, db, ctx.RequestServices.GetRequiredService<ICashboxAccess>());

    internal static IQueryable<Warehouse> VisibleWarehouses(CashDb db, long[]? branches) =>
        branches is null ? db.Set<Warehouse>() : db.Set<Warehouse>().Where(w => branches.Contains(w.BranchId));
}
