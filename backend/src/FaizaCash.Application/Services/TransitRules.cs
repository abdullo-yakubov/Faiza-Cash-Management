namespace FaizaDistribution.Application;

/// <summary>
/// Деньги в пути (передача между кассами и инкассация). Принять можно не больше отправленного; если принято меньше,
/// недостача фиксируется с пояснением и статусом discrepancy до решения бухгалтера. Сумма в пути = отправлено −
/// принято − недостача, поэтому деньги не могут одновременно числиться в двух кассах.
/// </summary>
public static class TransitRules
{
    public const string InTransit = "in_transit", Received = "received", Discrepancy = "discrepancy", Resolved = "resolved", Returned = "returned";

    public static (string Status, decimal Shortage, string? Error) Receive(string status, decimal amount, decimal received, string? note)
    {
        if (status != InTransit) return (status, 0, "Принять можно только деньги в пути.");
        if (received <= 0 || received > amount || decimal.Round(received, 2) != received) return (status, 0, "Принятая сумма должна быть больше нуля и не больше отправленной.");
        if (received == amount) return (Received, 0, null);
        if (string.IsNullOrWhiteSpace(note) || note.Trim().Length < 3) return (status, 0, "Принято меньше отправленного: опишите расхождение.");
        return (Discrepancy, amount - received, null);
    }

    public static bool CountsAsInTransit(string status) => status == InTransit;
}
