using Microsoft.AspNetCore.Http;

namespace FaizaDistribution.Infrastructure;

/// <summary>Protects money-related mutations when administrative and financial duties are separated.</summary>
public static class FinancialDutyPolicy
{
    private static readonly PathString[] FinancialPaths =
    [
        "/api/finance", "/api/operations", "/api/shifts", "/api/transfers",
        "/api/settlements", "/api/representative-receipts", "/api/approvals",
        "/api/integration/v1/settlements"
    ];

    public static bool Denies(string method, PathString path, IEnumerable<string> roles, bool separateAdminDuties)
    {
        if (!separateAdminDuties || HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method))
            return false;
        var assigned = roles.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return assigned.Contains("admin")
            && !assigned.Overlaps(["accountant", "cashier", "manager"])
            && FinancialPaths.Any(prefix => path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase));
    }
}
