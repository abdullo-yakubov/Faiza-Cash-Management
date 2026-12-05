using System.Globalization;
using Npgsql;

namespace FaizaDistribution.Infrastructure.Services;

/// <summary>
/// Control totals of a database: read in the same snapshot as the dump when a backup is created and recomputed
/// after a restore. Equal totals show that money, stock and debts survived the round trip.
/// </summary>
public sealed record BackupControls(
    long Operations,
    long PostedOperations,
    long AuditEvents,
    IReadOnlyDictionary<string, decimal> CashByCurrency,
    decimal SettlementsOutstanding,
    decimal? StockOnHand,
    long? StockBalances)
{
    /// <summary>
    /// Reads the totals. Cash = cashbox openings + posted income − posted expense, by currency code.
    /// Stock totals are null when the warehouse module tables do not exist.
    /// </summary>
    public static async Task<BackupControls> ReadAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction, CancellationToken ct)
    {
        async Task<T> Scalar<T>(string sql)
        {
            await using var command = new NpgsqlCommand(sql, connection, transaction);
            return (T)Convert.ChangeType((await command.ExecuteScalarAsync(ct))!, typeof(T), CultureInfo.InvariantCulture);
        }

        var cash = new Dictionary<string, decimal>(StringComparer.Ordinal);
        await using (var command = new NpgsqlCommand("""
            SELECT cur."Code", coalesce(sum(x.amount), 0)
            FROM "Currencies" cur
            LEFT JOIN "Cashboxes" c ON c."CurrencyId" = cur."Id"
            LEFT JOIN (
                SELECT "CashboxId", "Amount" AS amount FROM "Openings"
                UNION ALL
                SELECT "CashboxId", CASE WHEN "Type" = 'income' THEN "Amount" ELSE -"Amount" END FROM "Operations" WHERE "Status" = 'posted'
            ) x ON x."CashboxId" = c."Id"
            GROUP BY cur."Code" ORDER BY cur."Code"
            """, connection, transaction))
        await using (var reader = await command.ExecuteReaderAsync(ct))
            while (await reader.ReadAsync(ct)) cash[reader.GetString(0)] = reader.GetDecimal(1);

        var hasStock = await Scalar<bool>("SELECT to_regclass('public.\"DistStockBalances\"') IS NOT NULL");
        return new(
            await Scalar<long>("SELECT count(*) FROM \"Operations\""),
            await Scalar<long>("SELECT count(*) FROM \"Operations\" WHERE \"Status\" = 'posted'"),
            await Scalar<long>("SELECT count(*) FROM \"AuditEvents\""),
            cash,
            await Scalar<decimal>("SELECT coalesce(sum(\"TotalAmount\" - \"PaidAmount\"), 0) FROM \"Settlements\" WHERE \"Status\" IN ('open', 'partially_paid')"),
            hasStock ? await Scalar<decimal>("SELECT coalesce(sum(\"OnHand\"), 0) FROM \"DistStockBalances\"") : null,
            hasStock ? await Scalar<long>("SELECT count(*) FROM \"DistStockBalances\"") : null);
    }

    /// <summary>Human-readable differences between expected (backup) and actual (restored) totals; empty when equal.</summary>
    public static IReadOnlyList<string> Compare(BackupControls expected, BackupControls actual)
    {
        var differences = new List<string>();
        void Check<T>(string name, T a, T b) { if (!EqualityComparer<T>.Default.Equals(a, b)) differences.Add($"{name}: {a} ≠ {b}"); }
        Check("Operations", expected.Operations, actual.Operations);
        Check("PostedOperations", expected.PostedOperations, actual.PostedOperations);
        // The restore adds its own audit rows only to the working database, never to the copy, so the count must match.
        Check("AuditEvents", expected.AuditEvents, actual.AuditEvents);
        Check("SettlementsOutstanding", expected.SettlementsOutstanding, actual.SettlementsOutstanding);
        Check("StockOnHand", expected.StockOnHand, actual.StockOnHand);
        Check("StockBalances", expected.StockBalances, actual.StockBalances);
        foreach (var code in expected.CashByCurrency.Keys.Union(actual.CashByCurrency.Keys).Order())
            Check("Cash " + code, expected.CashByCurrency.GetValueOrDefault(code), actual.CashByCurrency.GetValueOrDefault(code));
        return differences;
    }
}
