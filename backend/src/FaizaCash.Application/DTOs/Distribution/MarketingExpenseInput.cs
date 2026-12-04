namespace FaizaDistribution.Application;

/// <summary>Расход кампании: ссылка на РКО, банковский платёж или новая кредиторская задолженность перед партнёром кампании (DueDate).</summary>
public sealed record MarketingExpenseInput(DateOnly Date, decimal Amount, string Description, long? OperationId, long? BankTransactionId, DateOnly? PayableDueDate, Guid RequestKey);
