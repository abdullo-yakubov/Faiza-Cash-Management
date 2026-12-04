namespace FaizaDistribution.Application;

public static class SettlementRules
{
    public static string StatusFor(decimal total, decimal paid) =>
        paid <= 0 ? "open" : paid >= total ? "paid" : "partially_paid";
}
