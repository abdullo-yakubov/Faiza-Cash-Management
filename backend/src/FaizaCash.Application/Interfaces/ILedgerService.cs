namespace FaizaDistribution.Application;
public interface ILedgerService
{
    Task<object> Post(long id, int expectedVersion, Guid userId, bool privileged, CancellationToken cancellationToken=default);
    /// <summary>Проводит черновик внутри уже открытой вызывающим кодом транзакции Serializable.</summary>
    Task<object> PostWithinTransaction(long id, int expectedVersion, Guid userId, bool privileged, CancellationToken cancellationToken=default);
}
public sealed class BusinessException(string message, int statusCode=409) : Exception(message)
{
    public int StatusCode { get; }=statusCode;
}
