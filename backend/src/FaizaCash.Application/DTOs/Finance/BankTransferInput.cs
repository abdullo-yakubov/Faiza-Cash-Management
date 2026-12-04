namespace FaizaDistribution.Application;

/// <summary>Rate — единиц валюты получателя за единицу валюты отправителя; для одной валюты не указывается.</summary>
public sealed record BankTransferInput(long SourceAccountId, long TargetAccountId, DateOnly Date, decimal Amount, decimal? TargetAmount, decimal? Rate, string? Description, Guid RequestKey);
