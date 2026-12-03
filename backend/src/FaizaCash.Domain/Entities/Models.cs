namespace FaizaCash.Domain;
public class User { public string? Email { get; set; } public string? EmployeeCode { get; set; } public DateTime CreatedAt { get; set; } = DateTime.UtcNow; public string? TotpSecret { get; set; } public bool TotpEnabled { get; set; } public long TotpLastStep { get; set; } public string[] RecoveryCodes { get; set; } = []; public long SessionVersion { get; set; } public Guid Id { get; set; } = Guid.NewGuid(); public string Login { get; set; } = ""; public string PasswordHash { get; set; } = ""; public string FullName { get; set; } = ""; public bool Active { get; set; } = true; public bool MustChangePassword { get; set; } = true; public List<UserRole> UserRoles { get; set; } = []; }
public class Role { public short Id { get; set; } public string Code { get; set; } = ""; public string Name { get; set; } = ""; }
public class UserRole { public Guid UserId { get; set; } public short RoleId { get; set; } public User User { get; set; } = null!; public Role Role { get; set; } = null!; }
public class RefreshToken { public Guid Id { get; set; } = Guid.NewGuid(); public Guid UserId { get; set; } public User User { get; set; } = null!; public string Hash { get; set; } = ""; public DateTime ExpiresAt { get; set; } public DateTime? RevokedAt { get; set; } public Guid? ReplacedBy { get; set; } public Guid? SessionId { get; set; } }
public class LoginAttempt { public long Id { get; set; } public string Login { get; set; } = ""; public string Ip { get; set; } = ""; public bool Succeeded { get; set; } public DateTime CreatedAt { get; set; } = DateTime.UtcNow; }
public class Currency { public short Id { get; set; } public string Code { get; set; } = ""; public string Name { get; set; } = ""; public byte MinorUnits { get; set; } = 2; }
public class Branch { public long Id { get; set; } public string Code { get; set; } = ""; public string Name { get; set; } = ""; public string City { get; set; } = ""; public bool Active { get; set; } = true; }
public class Cashbox { public long Id { get; set; } public string Code { get; set; } = ""; public string Name { get; set; } = ""; public long BranchId { get; set; } public Branch Branch { get; set; } = null!; public short CurrencyId { get; set; } public Currency Currency { get; set; } = null!; public decimal? BalanceLimit { get; set; } public bool Active { get; set; } = true; public CashboxOpening? Opening { get; set; } public Guid? ResponsibleUserId { get; set; } public DateTime? ArchivedAt { get; set; } }
public class CashboxOpening { public long Id { get; set; } public long CashboxId { get; set; } public Cashbox Cashbox { get; set; } = null!; public DateOnly Date { get; set; } public decimal Amount { get; set; } public Guid CreatedBy { get; set; } public string? Basis { get; set; } }
public class Category { public long Id { get; set; } public string Type { get; set; } = ""; public long? ParentId { get; set; } public string Name { get; set; } = ""; public bool Active { get; set; } = true; }
public class Counterparty { public long Id { get; set; } public string Name { get; set; } = ""; public string Kind { get; set; } = "other"; public string? TaxCode { get; set; } public string? Contact { get; set; } public bool Active { get; set; } = true; }
public class Settlement { public long Id { get; set; } public long CounterpartyId { get; set; } public Counterparty Counterparty { get; set; } = null!; public string? CounterpartyNameSnapshot { get; set; } public string Direction { get; set; } = "receivable"; public string BasisType { get; set; } = "manual"; public string BasisReference { get; set; } = ""; public decimal TotalAmount { get; set; } public decimal PaidAmount { get; set; } public string Status { get; set; } = "open"; public long? BranchId { get; set; } public Branch? Branch { get; set; } public Guid? ResponsibleId { get; set; } public User? Responsible { get; set; } public Guid RequestKey { get; set; } = Guid.NewGuid(); public Guid? CreatedBy { get; set; } public string? CancelReason { get; set; } public DateTime? CancelledAt { get; set; } public Guid? CancelledBy { get; set; } public DateOnly DueDate { get; set; } public DateTime CreatedAt { get; set; } = DateTime.UtcNow; public List<PaymentAllocation> Allocations { get; set; } = []; }
public class PaymentAllocation { public long Id { get; set; } public long SettlementId { get; set; } public Settlement Settlement { get; set; } = null!; public long OperationId { get; set; } public CashOperation Operation { get; set; } = null!; public decimal Amount { get; set; } public DateTime CreatedAt { get; set; } = DateTime.UtcNow; public Guid CreatedBy { get; set; } }
public class DocumentType { public short Id { get; set; } public string Code { get; set; } = ""; public string Name { get; set; } = ""; public bool Active { get; set; } = true; }
public class CashOperation { public long Id { get; set; } public long CashboxId { get; set; } public DateOnly Date { get; set; } public string Type { get; set; } = ""; public string Status { get; set; } = "draft"; public decimal Amount { get; set; } public string Description { get; set; } = ""; public long CategoryId { get; set; } public Category Category { get; set; } = null!; public long? CounterpartyId { get; set; } public Counterparty? Counterparty { get; set; } public string? OrganizationNameSnapshot { get; set; } public string? CashboxNameSnapshot { get; set; } public string? CashboxCodeSnapshot { get; set; } public string? CategoryNameSnapshot { get; set; } public string? CounterpartyNameSnapshot { get; set; } public short? DocumentTypeId { get; set; } public string? DocumentNumber { get; set; } public long? ShiftId { get; set; } public long? PostingSeq { get; set; } public bool IsReversal { get; set; } public long? ReversalOfId { get; set; } public long? ReversalId { get; set; } public string? ReversalReason { get; set; } public long? TransferId { get; set; } public CashTransfer? Transfer { get; set; } public Guid RequestKey { get; set; } = Guid.NewGuid(); public Guid CreatedBy { get; set; } public User Author { get; set; } = null!; public Guid? PostedBy { get; set; } public DateTime? PostedAt { get; set; } public DateTime CreatedAt { get; set; } = DateTime.UtcNow; public DateTime UpdatedAt { get; set; } = DateTime.UtcNow; public int Version { get; set; } = 1; public bool RequiresApproval { get; set; } public DateTime? SubmittedAt { get; set; } public Guid? ApprovedBy { get; set; } public DateTime? ApprovedAt { get; set; } public string? RejectionReason { get; set; } }
public class CashTransfer { public long Id { get; set; } public long SourceCashboxId { get; set; } public long TargetCashboxId { get; set; } public DateOnly Date { get; set; } public decimal Amount { get; set; } public string Description { get; set; } = ""; public Guid RequestKey { get; set; } = Guid.NewGuid(); public Guid CreatedBy { get; set; } public DateTime CreatedAt { get; set; } = DateTime.UtcNow; public long? SourceOperationId { get; set; } public long? TargetOperationId { get; set; } public string? Number { get; set; } }
public class RepresentativeReceipt { public long Id { get; set; } public Guid RepresentativeId { get; set; } public long CounterpartyId { get; set; } public Counterparty Counterparty { get; set; } = null!; public string BasisType { get; set; } = "order"; public string BasisReference { get; set; } = ""; public decimal Amount { get; set; } public long CashboxId { get; set; } public string Status { get; set; } = "collected"; public Guid RequestKey { get; set; } = Guid.NewGuid(); public Guid CreatedBy { get; set; } public DateTime CreatedAt { get; set; } = DateTime.UtcNow; public DateTime? HandedOverAt { get; set; } public Guid? AcceptedBy { get; set; } public DateTime? AcceptedAt { get; set; } public string? CancelReason { get; set; } public DateTime? CancelledAt { get; set; } public Guid? CancelledBy { get; set; } public long? OperationId { get; set; } }
public class DocumentSequence { public long CashboxId { get; set; } public string Type { get; set; } = ""; public short Year { get; set; } public int LastNumber { get; set; } }
public class CashShift { public long Id { get; set; } public long CashboxId { get; set; } public DateOnly Date { get; set; } public string Status { get; set; } = "open"; public decimal OpeningBalance { get; set; } public decimal? ClosingBalance { get; set; } public decimal? ClosingDifference { get; set; } public string? ClosingNote { get; set; } public Guid OpenedBy { get; set; } public Guid? ClosedBy { get; set; } public DateTime OpenedAt { get; set; } = DateTime.UtcNow; public DateTime? ClosedAt { get; set; } public string? Number { get; set; } public string DifferenceStatus { get; set; } = "none"; public Guid? DifferenceReviewedBy { get; set; } public DateTime? DifferenceReviewedAt { get; set; } public string? DifferenceReviewNote { get; set; } }
public class AuditEvent { public long Id { get; set; } public Guid? UserId { get; set; } public string Action { get; set; } = ""; public string Entity { get; set; } = ""; public long? EntityId { get; set; } public string Details { get; set; } = "{}"; public DateTime CreatedAt { get; set; } = DateTime.UtcNow; public string? UserRole { get; set; } public string? IpAddress { get; set; } public string? UserAgent { get; set; } public Guid? SessionId { get; set; } public long? BranchId { get; set; } public long? CashboxId { get; set; } public long? ShiftId { get; set; } public string? Reason { get; set; } public string Result { get; set; } = "success"; public string? CorrelationId { get; set; } }

public class CashAccess { public Guid UserId { get; set; } public long CashboxId { get; set; } }
public class Organization { public int Id { get; set; } = 1; public string Name { get; set; } = "ООО «Фаиза»"; public string Currency { get; set; } = "TJS"; public string TimeZone { get; set; } = "Asia/Dushanbe"; public decimal? ApprovalThreshold { get; set; } public int IdleLockMinutes { get; set; } = 3; public int SessionAbsoluteHours { get; set; } = 12; }
/// <summary>Сеанс входа сотрудника. Один вход с устройства — один сеанс; refresh-токены сеанса ротируются.</summary>
public class UserSession
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime LastActivityAt { get; set; } = DateTime.UtcNow;
    public DateTime AbsoluteExpiresAt { get; set; }
    public DateTime? LockedAt { get; set; }
    public int UnlockFailures { get; set; }
    public DateTime? RevokedAt { get; set; }
    public string? RevokeReason { get; set; }
    public string IpAddress { get; set; } = "";
    public string UserAgent { get; set; } = "";
    public string DeviceHash { get; set; } = "";
}

/// <summary>История решений по документу, требующему согласования.</summary>
public class OperationApproval
{
    public long Id { get; set; }
    public long OperationId { get; set; }
    public string Action { get; set; } = "";
    public Guid ActorId { get; set; }
    public string? Reason { get; set; }
    public decimal Amount { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Атомарные счётчики номеров: сотрудники, смены, переводы, коды касс.</summary>
public class NumberSequence
{
    public string Scope { get; set; } = "";
    public int Year { get; set; }
    public long LastNumber { get; set; }
}

/// <summary>Звено хеш-цепочки журнала. Хранится отдельно, потому что строки журнала неизменяемы.</summary>
public class AuditSeal
{
    public long Seq { get; set; }
    public long EventId { get; set; }
    public string PrevHash { get; set; } = "";
    public string Hash { get; set; } = "";
    public DateTime SealedAt { get; set; } = DateTime.UtcNow;
}
