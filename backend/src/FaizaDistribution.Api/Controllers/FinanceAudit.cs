namespace FaizaDistribution.Api;

public static partial class ApiEndpoints
{
    /// <summary>Читаемые названия бизнес-событий финансового модуля V10 для журнала аудита.</summary>
    internal static readonly Dictionary<string, string> FinanceAuditActions = new()
    {
        ["currency_created"] = "Добавлена валюта", ["bank_created"] = "Добавлен банк", ["bank_account_created"] = "Открыт банковский счёт", ["bank_account_closed"] = "Закрыт банковский счёт",
        ["bank_transaction_posted"] = "Проведена банковская операция", ["bank_transaction_reversed"] = "Сторнирована банковская операция", ["bank_transfer_posted"] = "Перевод между счетами",
        ["cash_bank_movement_posted"] = "Внесение или снятие наличных", ["bank_statement_imported"] = "Загружена банковская выписка",
        ["bank_statement_line_matched"] = "Строка выписки сопоставлена", ["bank_statement_line_ignored"] = "Строка выписки пропущена", ["bank_statement_line_unmatched"] = "Отменено сопоставление выписки",
        ["cash_transit_dispatched"] = "Инкассация отправлена", ["cash_transit_received"] = "Инкассация принята", ["cash_transit_discrepancy"] = "Расхождение при приёме денег",
        ["cash_transit_resolved"] = "Расхождение урегулировано", ["cash_transit_returned"] = "Деньги в пути возвращены",
        ["planned_payment_created"] = "Добавлен плановый платёж", ["planned_payment_done"] = "Плановый платёж исполнен", ["planned_payment_cancelled"] = "Плановый платёж отменён", ["budget_set"] = "Установлен бюджет статьи",
        ["approval_limit_created"] = "Добавлено правило согласования", ["approval_limit_deactivated"] = "Отключено правило согласования",
        ["settlement_created_from_source"] = "Задолженность создана документом", ["settlement_payment_released"] = "Погашение задолженности снято сторно",
        ["integration_applied"] = "Обмен с учётной системой применён", ["integration_replayed"] = "Повтор обмена с учётной системой", ["integration_conflict"] = "Конфликт обмена с учётной системой",
        ["integration_exchange"] = "Обмен с учётной системой", ["integration_missing_counterparty"] = "Обмен: контрагент не найден",
        ["payment_request_created"] = "Создана заявка на платёж", ["payment_request_updated"] = "Изменена заявка на платёж", ["payment_request_submitted"] = "Заявка на платёж отправлена на согласование",
        ["payment_request_approved_level"] = "Заявка на платёж согласована (уровень)", ["payment_request_approved"] = "Заявка на платёж согласована", ["payment_request_rejected"] = "Заявка на платёж отклонена",
        ["payment_request_cancelled"] = "Заявка на платёж отменена", ["payment_request_posted"] = "Проведён платёж по заявке",
        ["scenario_created"] = "Создан сценарий финансового плана", ["scenario_updated"] = "Изменён сценарий финансового плана",
    };

    internal static readonly Dictionary<string, string> FinanceAuditEntities = new()
    {
        ["bank"] = "Банк", ["Bank"] = "Банк", ["bank_account"] = "Банковский счёт", ["BankAccount"] = "Банковский счёт", ["bank_transaction"] = "Банковская операция", ["BankTransaction"] = "Банковская операция",
        ["bank_transfer"] = "Перевод между счетами", ["BankTransfer"] = "Перевод между счетами", ["cash_bank_movement"] = "Внесение или снятие наличных", ["CashBankMovement"] = "Внесение или снятие наличных",
        ["bank_statement_import"] = "Банковская выписка", ["BankStatementImport"] = "Банковская выписка", ["bank_statement_line"] = "Строка выписки", ["BankStatementLine"] = "Строка выписки",
        ["cash_transit"] = "Деньги в пути", ["CashTransit"] = "Деньги в пути", ["planned_payment"] = "Плановый платёж", ["PlannedPayment"] = "Плановый платёж", ["budget"] = "Бюджет", ["Budget"] = "Бюджет",
        ["approval_limit"] = "Правило согласования", ["ApprovalLimit"] = "Правило согласования", ["currency"] = "Валюта", ["Currency"] = "Валюта", ["PaymentAllocation"] = "Погашение задолженности",
        ["payment_request"] = "Заявка на платёж", ["PaymentRequest"] = "Заявка на платёж", ["PaymentRequestDecision"] = "Решение по заявке на платёж",
        ["budget_scenario"] = "Сценарий финансового плана", ["BudgetScenario"] = "Сценарий финансового плана",
    };
}
