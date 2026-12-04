using FaizaDistribution.Domain;

namespace FaizaDistribution.Application;

/// <summary>Деньги в пути: отправка, приём (полный или с расхождением), возврат и решение по расхождению.</summary>
public interface ICashTransitService
{
    Task<FinanceResult<CashTransit>> Dispatch(CashTransitInput input, Guid userId, CancellationToken ct = default);
    Task<CashTransit> Receive(long id, TransitReceiveInput input, Guid userId, CancellationToken ct = default);
    Task<CashTransit> Return(long id, TransitNoteInput input, Guid userId, CancellationToken ct = default);
    Task<CashTransit> Resolve(long id, TransitNoteInput input, Guid userId, CancellationToken ct = default);
}
