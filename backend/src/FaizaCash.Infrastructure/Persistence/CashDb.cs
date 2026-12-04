using FaizaCash.Application;
using FaizaCash.Domain;
using Microsoft.EntityFrameworkCore;

namespace FaizaCash.Infrastructure;

public class CashDb(DbContextOptions<CashDb> options, ICurrentActor? actor = null) : DbContext(options)
{
    public ICurrentActor? Actor => actor;

    public DbSet<User> Users => Set<User>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<UserRole> UserRoles => Set<UserRole>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<LoginAttempt> LoginAttempts => Set<LoginAttempt>();
    public DbSet<UserSession> Sessions => Set<UserSession>();
    public DbSet<CashAccess> CashAccess => Set<CashAccess>();

    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<Currency> Currencies => Set<Currency>();
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<Cashbox> Cashboxes => Set<Cashbox>();
    public DbSet<CashboxOpening> Openings => Set<CashboxOpening>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Counterparty> Counterparties => Set<Counterparty>();
    public DbSet<DocumentType> DocumentTypes => Set<DocumentType>();

    public DbSet<CashOperation> Operations => Set<CashOperation>();
    public DbSet<OperationApproval> Approvals => Set<OperationApproval>();
    public DbSet<DocumentSequence> Sequences => Set<DocumentSequence>();
    public DbSet<NumberSequence> NumberSequences => Set<NumberSequence>();
    public DbSet<CashShift> Shifts => Set<CashShift>();
    public DbSet<CashTransfer> Transfers => Set<CashTransfer>();
    public DbSet<Settlement> Settlements => Set<Settlement>();
    public DbSet<PaymentAllocation> PaymentAllocations => Set<PaymentAllocation>();
    public DbSet<RepresentativeReceipt> RepresentativeReceipts => Set<RepresentativeReceipt>();

    // V10 (агент 02): банк, деньги в пути, согласование, казначейство, интеграция.
    public DbSet<Bank> Banks => Set<Bank>();
    public DbSet<BankAccount> BankAccounts => Set<BankAccount>();
    public DbSet<BankTransaction> BankTransactions => Set<BankTransaction>();
    public DbSet<BankTransfer> BankTransfers => Set<BankTransfer>();
    public DbSet<CashBankMovement> CashBankMovements => Set<CashBankMovement>();
    public DbSet<BankStatementImport> BankStatementImports => Set<BankStatementImport>();
    public DbSet<BankStatementLine> BankStatementLines => Set<BankStatementLine>();
    public DbSet<CashTransit> CashTransits => Set<CashTransit>();
    public DbSet<ApprovalLimit> ApprovalLimits => Set<ApprovalLimit>();
    public DbSet<PlannedPayment> PlannedPayments => Set<PlannedPayment>();
    public DbSet<Budget> Budgets => Set<Budget>();
    public DbSet<IntegrationExchange> IntegrationExchanges => Set<IntegrationExchange>();

    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    public DbSet<AuditSeal> AuditSeals => Set<AuditSeal>();
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<PurchaseOrderLine> PurchaseOrderLines => Set<PurchaseOrderLine>();

    /// <summary>Every save also writes technical <c>data_*</c> audit rows in the same transaction.</summary>
    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        AuditEvents.AddRange(DataChangeAuditor.BuildEvents(ChangeTracker, actor));
        return base.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Entity mappings live in <c>Persistence/Configurations</c>, one class per entity.</summary>
    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CashDb).Assembly);
}
