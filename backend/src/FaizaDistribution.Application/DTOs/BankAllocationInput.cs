namespace FaizaDistribution.Application;

/// <summary>Погашение задолженности банковской строкой (V10): поступление по дебиторке, списание по кредиторке.</summary>
public sealed record BankAllocationInput(long BankTransactionId, decimal Amount);
