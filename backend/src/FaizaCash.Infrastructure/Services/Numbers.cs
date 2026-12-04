using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Infrastructure;

/// <summary>
/// Номера объектов: EMP-000001, SHF-2026-000001, TRF-2026-000001, CASH-DSH-001.
/// Счётчик увеличивается одним оператором INSERT ... ON CONFLICT DO UPDATE ... RETURNING:
/// строка блокируется до конца транзакции, поэтому параллельные запросы не получат один номер,
/// а при откате транзакции номер не расходуется. MAX + 1 не используется.
/// </summary>
public static class Numbers
{
    // ToListAsync без операторов: EF не оборачивает INSERT в подзапрос.
    public static async Task<long> Next(CashDb db, string scope, int year, CancellationToken ct = default) =>
        (await db.Database.SqlQuery<long>($"""
            INSERT INTO "NumberSequences" ("Scope","Year","LastNumber") VALUES ({scope},{year},1)
            ON CONFLICT ("Scope","Year") DO UPDATE SET "LastNumber" = "NumberSequences"."LastNumber" + 1
            RETURNING "LastNumber" AS "Value"
            """).ToListAsync(ct)).Single();

    public static async Task<string> Employee(CashDb db, CancellationToken ct = default) => $"EMP-{await Next(db, "employee", 0, ct):D6}";
    public static async Task<string> Shift(CashDb db, DateOnly date, CancellationToken ct = default) => $"SHF-{date.Year}-{await Next(db, "shift", date.Year, ct):D6}";
    public static async Task<string> Transfer(CashDb db, DateOnly date, CancellationToken ct = default) => $"TRF-{date.Year}-{await Next(db, "transfer", date.Year, ct):D6}";
    public static async Task<string> Cashbox(CashDb db, Branch branch, CancellationToken ct = default)
    {
        var city = branch.Code.StartsWith("BR-", StringComparison.Ordinal) ? branch.Code[3..] : branch.Code;
        return $"CASH-{city}-{await Next(db, "cashbox:" + branch.Id, 0, ct):D3}";
    }
}
