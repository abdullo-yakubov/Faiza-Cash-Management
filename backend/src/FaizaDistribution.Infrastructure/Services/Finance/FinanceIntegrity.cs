using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Infrastructure;

/// <summary>Результат одной проверки целостности: число нарушений и до 50 примеров.</summary>
public sealed record IntegrityCheck(string Code, string Title, string Severity, int Count, IReadOnlyList<string> Samples);

/// <summary>Строка SQL-проверки: идентификатор объекта и пояснение.</summary>
public sealed class IntegrityIssue
{
    public long Id { get; set; }
    public string Detail { get; set; } = "";
}

/// <summary>
/// Независимая сверка финансовой целостности на уровне базы данных (V10, F02.2). Остатки касс пересчитываются
/// SQL-запросом напрямую по таблицам и сравниваются с <see cref="IBalanceService"/>, закрытыми сменами и
/// отрицательными остатками на любую дату; расчёты — с распределениями платежей; парные документы — между собой.
/// Проверка только читает данные и ничего не исправляет.
/// </summary>
public static class FinanceIntegrity
{
    static readonly (string Code, string Title, string Severity, string Sql)[] Checks =
    [
        ("cash_negative_running", "Отрицательный остаток кассы на какую-либо дату", "critical", """
            SELECT x."CashboxId" AS "Id", 'дата ' || x."Date" || ', остаток ' || x.running AS "Detail" FROM (
              SELECT o."CashboxId", o."Date", coalesce(op."Amount",0) + sum(CASE WHEN o."Type"='income' THEN o."Amount" ELSE -o."Amount" END)
                OVER (PARTITION BY o."CashboxId" ORDER BY o."Date", o."PostingSeq") AS running
              FROM "Operations" o LEFT JOIN "Openings" op ON op."CashboxId"=o."CashboxId"
              WHERE o."Status"='posted') x WHERE x.running < 0
            """),
        ("shift_closing_mismatch", "Закрытая смена: ожидаемый остаток не совпадает с пересчётом по документам", "critical", """
            SELECT s."Id", 'смена ' || coalesce(s."Number", s."Id"::text) || ': по смене ' || (s."ClosingBalance" - coalesce(s."ClosingDifference",0)) || ', по документам ' || calc.balance AS "Detail"
            FROM "Shifts" s CROSS JOIN LATERAL (
              SELECT coalesce((SELECT "Amount" FROM "Openings" op WHERE op."CashboxId"=s."CashboxId" AND op."Date"<=s."Date"),0)
                + coalesce((SELECT sum(CASE WHEN o."Type"='income' THEN o."Amount" ELSE -o."Amount" END) FROM "Operations" o
                            WHERE o."CashboxId"=s."CashboxId" AND o."Status"='posted' AND o."Date"<=s."Date"),0) AS balance) calc
            WHERE s."Status"='closed' AND s."ClosingBalance" IS NOT NULL AND s."ClosingBalance" - coalesce(s."ClosingDifference",0) <> calc.balance
            """),
        ("posted_without_shift", "Проведённый документ без кассовой смены (историческая запись)", "warning", """
            SELECT o."Id", coalesce(o."DocumentNumber",'') || ' от ' || o."Date" AS "Detail" FROM "Operations" o WHERE o."Status"='posted' AND o."ShiftId" IS NULL
            """),
        ("settlement_paid_mismatch", "Оплачено по задолженности не равно сумме распределённых платежей", "critical", """
            SELECT s."Id", 'оплачено ' || s."PaidAmount" || ', распределено ' || coalesce(a.total,0) AS "Detail" FROM "Settlements" s
            LEFT JOIN (SELECT "SettlementId", sum("Amount") AS total FROM "PaymentAllocations" GROUP BY "SettlementId") a ON a."SettlementId"=s."Id"
            WHERE s."PaidAmount" <> coalesce(a.total,0)
            """),
        ("settlement_status_mismatch", "Статус задолженности не соответствует оплате", "critical", """
            SELECT s."Id", s."Status" || ': ' || s."PaidAmount" || ' из ' || s."TotalAmount" AS "Detail" FROM "Settlements" s
            WHERE s."Status" <> 'cancelled' AND s."Status" <> CASE WHEN s."PaidAmount"<=0 THEN 'open' WHEN s."PaidAmount">=s."TotalAmount" THEN 'paid' ELSE 'partially_paid' END
            """),
        ("allocation_over_payment", "Платёж распределён на сумму больше самого платежа", "critical", """
            SELECT o."Id", o."DocumentNumber" || ': платёж ' || o."Amount" || ', распределено ' || sum(a."Amount") AS "Detail"
            FROM "PaymentAllocations" a JOIN "Operations" o ON o."Id"=a."OperationId" GROUP BY o."Id", o."DocumentNumber", o."Amount" HAVING sum(a."Amount") > o."Amount"
            """),
        ("allocation_reversed_payment", "Сторнированный или непроведённый платёж погашает задолженность", "critical", """
            SELECT a."Id", 'операция ' || a."OperationId" AS "Detail" FROM "PaymentAllocations" a JOIN "Operations" o ON o."Id"=a."OperationId"
            WHERE o."Status"<>'posted' OR o."ReversalId" IS NOT NULL OR o."IsReversal"
            """),
        ("bank_allocation_over_payment", "Банковский платёж распределён на сумму больше самого платежа", "critical", """
            SELECT t."Id", t."Number" || ': платёж ' || t."Amount" || ', распределено ' || sum(a."Amount") AS "Detail"
            FROM "PaymentAllocations" a JOIN "BankTransactions" t ON t."Id"=a."BankTransactionId" GROUP BY t."Id", t."Number", t."Amount" HAVING sum(a."Amount") > t."Amount"
            """),
        ("bank_allocation_reversed_payment", "Сторнированная банковская строка погашает задолженность", "critical", """
            SELECT a."Id", 'банковская строка ' || a."BankTransactionId" AS "Detail" FROM "PaymentAllocations" a JOIN "BankTransactions" t ON t."Id"=a."BankTransactionId"
            WHERE t."ReversalId" IS NOT NULL OR t."Kind" NOT IN ('receipt','payment')
            """),
        ("stock_reserved_mismatch", "Резерв строки остатка не равен сумме активных резервов заказов", "critical", """
            SELECT b."Id", 'резерв ' || b."Reserved" || ', по заказам ' || coalesce(r.total, 0) AS "Detail" FROM "DistStockBalances" b
            LEFT JOIN (SELECT "StockBalanceId", sum("Quantity" - "ConsumedQuantity") AS total FROM "DistStockReservations" WHERE "Status" = 'active' GROUP BY "StockBalanceId") r ON r."StockBalanceId" = b."Id"
            WHERE b."Reserved" <> coalesce(r.total, 0)
            """),
        ("receipt_without_document", "Принятая расписка без проведённого приходного документа (историческая запись)", "warning", """
            SELECT r."Id", 'расписка ' || r."Id" || ' на ' || r."Amount" AS "Detail" FROM "RepresentativeReceipts" r
            LEFT JOIN "Operations" o ON o."Id"=r."OperationId"
            WHERE r."Status"='accepted' AND (o."Id" IS NULL OR o."Status"<>'posted' OR o."Amount"<>r."Amount" OR o."Type"<>'income')
            """),
        ("transfer_sides_mismatch", "Межкассовый перевод без пары проведённых документов на ту же сумму", "critical", """
            SELECT t."Id", coalesce(t."Number", t."Id"::text) AS "Detail" FROM "Transfers" t
            LEFT JOIN "Operations" s ON s."Id"=t."SourceOperationId" LEFT JOIN "Operations" d ON d."Id"=t."TargetOperationId"
            WHERE s."Id" IS NULL OR d."Id" IS NULL OR s."Amount"<>t."Amount" OR d."Amount"<>t."Amount" OR s."Type"<>'expense' OR d."Type"<>'income' OR s."Status"<>'posted' OR d."Status"<>'posted'
            """),
        ("bank_negative_running", "Отрицательный остаток банковского счёта на какую-либо дату", "critical", """
            SELECT x."BankAccountId" AS "Id", 'дата ' || x."Date" || ', остаток ' || x.running AS "Detail" FROM (
              SELECT t."BankAccountId", t."Date", a."OpeningBalance" + sum(CASE WHEN t."Type"='income' THEN t."Amount" ELSE -t."Amount" END)
                OVER (PARTITION BY t."BankAccountId" ORDER BY t."Date", t."PostingSeq") AS running
              FROM "BankTransactions" t JOIN "BankAccounts" a ON a."Id"=t."BankAccountId") x WHERE x.running < 0
            """),
        ("bank_transfer_sides", "Перевод между счетами без двух банковских строк", "critical", """
            SELECT b."Id", b."Number" AS "Detail" FROM "BankTransfers" b
            LEFT JOIN "BankTransactions" s ON s."Id"=b."SourceTransactionId" LEFT JOIN "BankTransactions" d ON d."Id"=b."TargetTransactionId"
            WHERE s."Id" IS NULL OR d."Id" IS NULL OR s."Amount"<>b."Amount" OR d."Amount"<>b."TargetAmount"
            """),
        ("cash_bank_sides", "Внесение/снятие наличных без кассового документа или банковской строки", "critical", """
            SELECT m."Id", m."Number" AS "Detail" FROM "CashBankMovements" m
            LEFT JOIN "Operations" o ON o."Id"=m."OperationId" LEFT JOIN "BankTransactions" t ON t."Id"=m."BankTransactionId"
            WHERE o."Id" IS NULL OR t."Id" IS NULL OR o."Amount"<>m."Amount" OR t."Amount"<>m."Amount" OR o."Status"<>'posted'
               OR (m."Direction"='deposit' AND (o."Type"<>'expense' OR t."Type"<>'income')) OR (m."Direction"='withdrawal' AND (o."Type"<>'income' OR t."Type"<>'expense'))
            """),
        ("transit_documents", "Перемещение денег без документа отправки или приёма", "critical", """
            SELECT c."Id", c."Number" || ' (' || c."Status" || ')' AS "Detail" FROM "CashTransits" c
            LEFT JOIN "Operations" d ON d."Id"=c."DispatchOperationId"
            WHERE d."Id" IS NULL OR d."Amount"<>c."Amount"
               OR (c."Status" IN ('received','discrepancy','resolved') AND c."ReceiveOperationId" IS NULL AND c."ReceiveBankTransactionId" IS NULL)
               OR (c."Status"='returned' AND c."ReturnOperationId" IS NULL)
            """),
        ("statement_line_mismatch", "Строка выписки сопоставлена с банковской строкой другой суммы или счёта", "critical", """
            SELECT l."Id", 'строка выписки ' || l."Id" AS "Detail" FROM "BankStatementLines" l JOIN "BankTransactions" t ON t."Id"=l."BankTransactionId"
            WHERE t."BankAccountId"<>l."BankAccountId" OR t."Amount"<>l."Amount" OR t."Type"<>l."Type"
            """),
    ];

    public static async Task<object> Run(CashDb db, IBalanceService balances, CancellationToken ct)
    {
        var results = new List<IntegrityCheck>();
        foreach (var (code, title, severity, sql) in Checks)
        {
            var issues = await db.Database.SqlQueryRaw<IntegrityIssue>(sql).Take(51).ToListAsync(ct);
            var count = issues.Count <= 50 ? issues.Count : await db.Database.SqlQueryRaw<IntegrityIssue>(sql).CountAsync(ct);
            results.Add(new IntegrityCheck(code, title, severity, count, issues.Take(50).Select(i => $"#{i.Id}: {i.Detail}").ToList()));
        }
        // Остаток каждой кассы: независимый SQL-пересчёт против IBalanceService на сегодня.
        var today = BusinessClock.Today;
        var sqlBalances = await db.Database.SqlQueryRaw<IntegrityBalance>("""
            SELECT c."Id", coalesce((SELECT "Amount" FROM "Openings" op WHERE op."CashboxId"=c."Id" AND op."Date"<={0}),0)
              + coalesce((SELECT sum(CASE WHEN o."Type"='income' THEN o."Amount" ELSE -o."Amount" END) FROM "Operations" o WHERE o."CashboxId"=c."Id" AND o."Status"='posted' AND o."Date"<={0}),0) AS "Balance"
            FROM "Cashboxes" c
            """, today).ToListAsync(ct);
        var service = await balances.AtAsync(sqlBalances.Select(x => x.Id).ToArray(), today, ct);
        var mismatched = sqlBalances.Where(x => service.GetValueOrDefault(x.Id) != x.Balance).Select(x => $"#{x.Id}: SQL {x.Balance:0.00}, сервис {service.GetValueOrDefault(x.Id):0.00}").ToList();
        results.Insert(0, new IntegrityCheck("cash_balance_service", "Остаток кассы: SQL-пересчёт не совпадает с IBalanceService", "critical", mismatched.Count, mismatched.Take(50).ToList()));
        return new
        {
            checkedAt = DateTime.UtcNow, date = today, ok = results.All(r => r.Count == 0 || r.Severity != "critical"),
            critical = results.Where(r => r.Severity == "critical").Sum(r => r.Count), warnings = results.Where(r => r.Severity == "warning").Sum(r => r.Count),
            cashboxes = sqlBalances.Count, checks = results,
            note = "Проверка только читает данные. Исторические расхождения исправляются отдельной процедурой сверки с документальным основанием, а не автоматическим изменением сумм."
        };
    }
}

/// <summary>Остаток кассы из независимого SQL-пересчёта.</summary>
public sealed class IntegrityBalance
{
    public long Id { get; set; }
    public decimal Balance { get; set; }
}
