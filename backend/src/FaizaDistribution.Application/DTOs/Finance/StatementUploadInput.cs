namespace FaizaDistribution.Application;

/// <summary>Файл выписки в Base64 (CSV или XLSX). Preview ничего не сохраняет; import сохраняет строки, кроме повторов.</summary>
public sealed record StatementUploadInput(long BankAccountId, string? FileName, string? ContentBase64, decimal? ClosingBalance, Guid RequestKey);
