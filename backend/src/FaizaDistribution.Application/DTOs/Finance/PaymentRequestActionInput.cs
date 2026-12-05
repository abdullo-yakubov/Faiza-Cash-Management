namespace FaizaDistribution.Application;

/// <summary>Действие над заявкой на платёж с проверкой версии; причина обязательна для отклонения и отмены.</summary>
public sealed record PaymentRequestActionInput(int ExpectedVersion, string? Reason);
