namespace FaizaDistribution.Api;

/// <summary>
/// Роли ERP V10.1 (D-011). Сотрудник только с ERP-ролями работает лишь с разделами дистрибуции:
/// AccessMiddleware запрещает ему кассу, банк, задолженности, отчёты, аудит и администрирование,
/// даже если для определения филиала ему назначена касса. Права внутри дистрибуции — в DistributionApi.
/// </summary>
public static class ErpRoles
{
    public const string Storekeeper = "storekeeper", SalesRep = "sales_rep", Logistician = "logistician", Marketer = "marketer";

    public static readonly string[] All = [Storekeeper, SalesRep, Logistician, Marketer];

    /// <summary>Роли V8.1, которым доступны кассовые и финансовые разделы (каждый маршрут проверяет их сам).</summary>
    public static readonly string[] Core = ["admin", "accountant", "cashier", "manager", "auditor"];

    /// <summary>Названия для первичного заполнения справочника ролей.</summary>
    public static readonly (string Code, string Name)[] Seed =
    [
        ("admin", "Администратор"), ("accountant", "Бухгалтер"), ("manager", "Руководитель"), ("auditor", "Аудитор"), ("cashier", "Кассир"),
        (Storekeeper, "Кладовщик"), (SalesRep, "Торговый представитель"), (Logistician, "Логист"), (Marketer, "Маркетолог"),
    ];

    /// <summary>Маршруты, открытые сотруднику только с ERP-ролями. Остальное — 403 erp_scope.</summary>
    static readonly string[] AllowedPrefixes =
    [
        "/api/auth", "/api/time", "/api/distribution", "/api/currencies", "/api/branches", "/api/roles", "/api/analytics/distribution",
    ];

    /// <summary>Справочники, которые оболочка интерфейса читает при входе; только чтение.</summary>
    static readonly string[] AllowedReads = ["/api/settings", "/api/counterparties"];

    public static bool ErpOnly(IReadOnlyCollection<string> roles) => roles.Count > 0 && !roles.Any(Core.Contains);

    public static bool Allows(PathString path, string method)
    {
        if (AllowedPrefixes.Any(p => path.StartsWithSegments(p, StringComparison.OrdinalIgnoreCase))) return true;
        return method is "GET" or "HEAD" && AllowedReads.Any(p => path.Equals(p, StringComparison.OrdinalIgnoreCase));
    }
}
