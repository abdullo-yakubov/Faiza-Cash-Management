namespace FaizaDistribution.Application;

/// <summary>Direction: deposit — внесение наличных на счёт, withdrawal — снятие наличных со счёта в кассу.</summary>
public sealed record CashBankInput(string? Direction, long CashboxId, long BankAccountId, DateOnly Date, decimal Amount, string? Description, Guid RequestKey);
