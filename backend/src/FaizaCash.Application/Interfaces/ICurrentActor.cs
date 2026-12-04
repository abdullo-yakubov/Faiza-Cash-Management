using FaizaDistribution.Domain;
namespace FaizaDistribution.Application;
public interface ICurrentActor { Guid? UserId { get; } AuditContext? Context => null; }

/// <summary>Контекст запроса для журнала: роль, адрес, браузер, сеанс, идентификатор корреляции.</summary>
public sealed record AuditContext(string? UserRole, string? IpAddress, string? UserAgent, Guid? SessionId, string? CorrelationId)
{
    public void ApplyTo(AuditEvent row)
    {
        row.UserRole ??= UserRole;
        row.IpAddress ??= IpAddress;
        row.UserAgent ??= UserAgent;
        row.SessionId ??= SessionId;
        row.CorrelationId ??= CorrelationId;
    }
}

/// <summary>Необязательные поля события: область данных, причина и результат действия.</summary>
public sealed record AuditScope(long? CashboxId = null, long? ShiftId = null, long? BranchId = null, string? Reason = null, string Result = "success");
