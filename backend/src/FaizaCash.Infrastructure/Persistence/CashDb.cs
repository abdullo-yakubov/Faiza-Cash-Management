using Microsoft.EntityFrameworkCore;
using FaizaCash.Domain;
using FaizaCash.Application;
using System.Text.Json;
using System.Globalization;
namespace FaizaCash.Infrastructure;
public class CashDb(DbContextOptions<CashDb> options, ICurrentActor? actor = null) : DbContext(options)
{
    public ICurrentActor? Actor => actor;
    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken=default)
    {
        var events=ChangeTracker.Entries().Where(e=>e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Where(e=>e.Entity is not AuditEvent and not RefreshToken and not LoginAttempt and not UserSession and not AuditSeal and not NumberSequence)
            .Select(e=>{
                var fields=new[]{"Name","Code","Active","FullName","Currency","BalanceLimit","Amount","Description","Date","Type","Status","OpeningBalance","ClosingBalance","ClosingDifference","ClosingNote","ResponsibleId","CancelReason"};
                object? Safe(object? value)=>value is decimal amount?amount.ToString("0.00",CultureInfo.InvariantCulture):value;
                var changes=e.Properties.Where(p=>fields.Contains(p.Metadata.Name)&&(e.State!=EntityState.Modified||p.IsModified))
                    .ToDictionary(p=>p.Metadata.Name,p=>new {before=e.State==EntityState.Added?null:Safe(p.OriginalValue),after=e.State==EntityState.Deleted?null:Safe(p.CurrentValue)});
                var id=e.Properties.FirstOrDefault(p=>p.Metadata.Name=="Id")?.CurrentValue;
                var row=new AuditEvent {UserId=actor?.UserId,Action="data_"+e.State.ToString().ToLowerInvariant(),Entity=e.Metadata.ClrType.Name,EntityId=id is long number&&number>0?number:null,Details=JsonSerializer.Serialize(new {changes})};
                long? Long(string name)=>e.Properties.FirstOrDefault(p=>p.Metadata.Name==name)?.CurrentValue as long?;
                row.CashboxId=Long("CashboxId")??(e.Entity is Cashbox?row.EntityId:null);row.ShiftId=Long("ShiftId")??(e.Entity is CashShift?row.EntityId:null);row.BranchId=Long("BranchId")??(e.Entity is Branch?row.EntityId:null);
                actor?.Context?.ApplyTo(row);
                return row;
            }).ToArray();
        AuditEvents.AddRange(events);
        return base.SaveChangesAsync(cancellationToken);
    }
    public DbSet<User> Users => Set<User>(); public DbSet<Role> Roles => Set<Role>(); public DbSet<UserRole> UserRoles => Set<UserRole>(); public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>(); public DbSet<LoginAttempt> LoginAttempts => Set<LoginAttempt>(); public DbSet<Currency> Currencies => Set<Currency>(); public DbSet<Cashbox> Cashboxes => Set<Cashbox>(); public DbSet<CashboxOpening> Openings => Set<CashboxOpening>(); public DbSet<Category> Categories => Set<Category>(); public DbSet<Counterparty> Counterparties => Set<Counterparty>(); public DbSet<DocumentType> DocumentTypes => Set<DocumentType>(); public DbSet<CashOperation> Operations => Set<CashOperation>(); public DbSet<DocumentSequence> Sequences => Set<DocumentSequence>(); public DbSet<CashShift> Shifts => Set<CashShift>(); public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    public DbSet<CashAccess> CashAccess => Set<CashAccess>(); public DbSet<Organization> Organizations => Set<Organization>(); public DbSet<Branch> Branches => Set<Branch>(); public DbSet<CashTransfer> Transfers => Set<CashTransfer>(); public DbSet<Settlement> Settlements => Set<Settlement>(); public DbSet<PaymentAllocation> PaymentAllocations => Set<PaymentAllocation>(); public DbSet<RepresentativeReceipt> RepresentativeReceipts => Set<RepresentativeReceipt>();
    public DbSet<UserSession> Sessions => Set<UserSession>(); public DbSet<OperationApproval> Approvals => Set<OperationApproval>(); public DbSet<NumberSequence> NumberSequences => Set<NumberSequence>(); public DbSet<AuditSeal> AuditSeals => Set<AuditSeal>();
    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<CashAccess>().HasKey(x=>new { x.UserId,x.CashboxId });
        b.Entity<CashAccess>().HasOne<User>().WithMany().HasForeignKey(x=>x.UserId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<CashAccess>().HasOne<Cashbox>().WithMany().HasForeignKey(x=>x.CashboxId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<CashAccess>().HasIndex(x=>x.CashboxId);

        b.Entity<Organization>().HasKey(x=>x.Id);
        b.Entity<User>().HasIndex(x=>x.Login).IsUnique();
        b.Entity<User>().HasIndex(x=>x.Email).IsUnique().HasFilter("\"Email\" IS NOT NULL");
        b.Entity<User>().HasIndex(x=>x.EmployeeCode).IsUnique().HasFilter("\"EmployeeCode\" IS NOT NULL");
        b.Entity<UserSession>().HasIndex(x=>new{x.UserId,x.RevokedAt});
        b.Entity<UserSession>().HasOne<User>().WithMany().HasForeignKey(x=>x.UserId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<UserSession>().Property(x=>x.IpAddress).HasMaxLength(64); b.Entity<UserSession>().Property(x=>x.UserAgent).HasMaxLength(300); b.Entity<UserSession>().Property(x=>x.DeviceHash).HasMaxLength(64);
        b.Entity<RefreshToken>().HasOne<UserSession>().WithMany().HasForeignKey(x=>x.SessionId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<RefreshToken>().HasIndex(x=>x.SessionId);
        b.Entity<NumberSequence>().HasKey(x=>new{x.Scope,x.Year});
        b.Entity<AuditSeal>().HasKey(x=>x.Seq); b.Entity<AuditSeal>().Property(x=>x.Seq).ValueGeneratedNever();
        b.Entity<AuditSeal>().HasIndex(x=>x.EventId).IsUnique();
        b.Entity<AuditSeal>().HasOne<AuditEvent>().WithMany().HasForeignKey(x=>x.EventId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<AuditEvent>().HasIndex(x=>new{x.Entity,x.EntityId}); b.Entity<AuditEvent>().HasIndex(x=>x.UserId); b.Entity<AuditEvent>().HasIndex(x=>x.CashboxId); b.Entity<AuditEvent>().HasIndex(x=>x.Action);
        b.Entity<AuditEvent>().ToTable(t=>t.HasCheckConstraint("CK_AuditEvents_Result","\"Result\" IN ('success','denied','failed')"));
        b.Entity<OperationApproval>().HasOne<CashOperation>().WithMany().HasForeignKey(x=>x.OperationId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<OperationApproval>().HasOne<User>().WithMany().HasForeignKey(x=>x.ActorId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<OperationApproval>().HasIndex(x=>x.OperationId); b.Entity<OperationApproval>().Property(x=>x.Amount).HasPrecision(18,2);
        b.Entity<OperationApproval>().ToTable(t=>t.HasCheckConstraint("CK_OperationApprovals_Action","\"Action\" IN ('submitted','approved','rejected')"));
        b.Entity<Organization>().Property(x=>x.ApprovalThreshold).HasPrecision(18,2);
        b.Entity<Organization>().ToTable(t=>t.HasCheckConstraint("CK_Organizations_Session","\"IdleLockMinutes\" BETWEEN 1 AND 60 AND \"SessionAbsoluteHours\" BETWEEN 1 AND 24 AND (\"ApprovalThreshold\" IS NULL OR \"ApprovalThreshold\" > 0)"));
        b.Entity<User>().Property(x=>x.RecoveryCodes).HasDefaultValueSql("'{}'::text[]");
        b.Entity<Role>().HasIndex(x=>x.Code).IsUnique();
        b.Entity<UserRole>().HasKey(x=>new{x.UserId,x.RoleId});

        b.Entity<RefreshToken>().HasIndex(x=>x.Hash).IsUnique();
        b.Entity<RefreshToken>().HasOne<RefreshToken>().WithMany().HasForeignKey(x=>x.ReplacedBy).OnDelete(DeleteBehavior.Restrict);
        b.Entity<AuditEvent>().HasIndex(x=>x.CreatedAt);
        b.Entity<AuditEvent>().HasOne<User>().WithMany().HasForeignKey(x=>x.UserId).OnDelete(DeleteBehavior.SetNull);

        b.Entity<Currency>().HasIndex(x=>x.Code).IsUnique();
        b.Entity<Branch>().HasIndex(x=>x.Code).IsUnique();
        b.Entity<Branch>().ToTable(t=>t.HasCheckConstraint("CK_Branches_Code","char_length(btrim(\"Code\")) BETWEEN 2 AND 24"));
        b.Entity<Cashbox>().HasIndex(x=>x.Code).IsUnique();
        b.Entity<Cashbox>().HasOne(x=>x.Branch).WithMany().HasForeignKey(x=>x.BranchId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Cashbox>().HasOne(x=>x.Currency).WithMany().HasForeignKey(x=>x.CurrencyId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Cashbox>().HasOne<User>().WithMany().HasForeignKey(x=>x.ResponsibleUserId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Cashbox>().HasOne(x=>x.Opening).WithOne(x=>x.Cashbox).HasForeignKey<CashboxOpening>(x=>x.CashboxId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Cashbox>().Property(x=>x.BalanceLimit).HasPrecision(18,2);
        b.Entity<Cashbox>().ToTable(t=>t.HasCheckConstraint("CK_Cashboxes_BalanceLimit","\"BalanceLimit\" IS NULL OR \"BalanceLimit\" >= 0"));
        b.Entity<CashboxOpening>().Property(x=>x.Amount).HasPrecision(18,2);
        b.Entity<CashboxOpening>().HasOne<User>().WithMany().HasForeignKey(x=>x.CreatedBy).OnDelete(DeleteBehavior.Restrict);

        b.Entity<Category>().HasOne<Category>().WithMany().HasForeignKey(x=>x.ParentId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Category>().ToTable(t=>t.HasCheckConstraint("CK_Categories_Type","\"Type\" IN ('income','expense')"));
        b.Entity<Counterparty>().ToTable(t=>t.HasCheckConstraint("CK_Counterparties_Kind","\"Kind\" IN ('client','supplier','employee','other')"));
        b.Entity<Settlement>().Property(x=>x.TotalAmount).HasPrecision(18,2); b.Entity<Settlement>().Property(x=>x.PaidAmount).HasPrecision(18,2);
        b.Entity<Settlement>().HasOne(x=>x.Counterparty).WithMany().HasForeignKey(x=>x.CounterpartyId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Settlement>().HasIndex(x=>new{x.CounterpartyId,x.Status}); b.Entity<Settlement>().HasIndex(x=>new{x.Status,x.DueDate}); b.Entity<Settlement>().HasIndex(x=>new{x.CreatedBy,x.RequestKey}).IsUnique(); b.Entity<Settlement>().Property(x=>x.RequestKey).HasDefaultValueSql("gen_random_uuid()");
        b.Entity<Settlement>().HasOne(x=>x.Branch).WithMany().HasForeignKey(x=>x.BranchId).OnDelete(DeleteBehavior.Restrict); b.Entity<Settlement>().HasOne(x=>x.Responsible).WithMany().HasForeignKey(x=>x.ResponsibleId).OnDelete(DeleteBehavior.Restrict); b.Entity<Settlement>().HasOne<User>().WithMany().HasForeignKey(x=>x.CreatedBy).OnDelete(DeleteBehavior.Restrict); b.Entity<Settlement>().HasOne<User>().WithMany().HasForeignKey(x=>x.CancelledBy).OnDelete(DeleteBehavior.Restrict);
        b.Entity<RepresentativeReceipt>().HasOne<User>().WithMany().HasForeignKey(x=>x.CancelledBy).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Settlement>().ToTable(t=>{t.HasCheckConstraint("CK_Settlements_Status","\"Status\" IN ('open','partially_paid','paid','cancelled') AND (\"Status\" <> 'cancelled' OR (\"PaidAmount\" = 0 AND \"CancelledAt\" IS NOT NULL))");t.HasCheckConstraint("CK_Settlements_Direction","\"Direction\" IN ('receivable','payable')");t.HasCheckConstraint("CK_Settlements_Basis","\"BasisType\" IN ('order','delivery','return','manual') AND char_length(btrim(\"BasisReference\")) BETWEEN 1 AND 120");t.HasCheckConstraint("CK_Settlements_Amounts","\"TotalAmount\" > 0 AND \"PaidAmount\" >= 0 AND \"PaidAmount\" <= \"TotalAmount\"");});
        b.Entity<PaymentAllocation>().Property(x=>x.Amount).HasPrecision(18,2); b.Entity<PaymentAllocation>().HasIndex(x=>new{x.SettlementId,x.OperationId}).IsUnique(); b.Entity<PaymentAllocation>().HasOne(x=>x.Settlement).WithMany(x=>x.Allocations).HasForeignKey(x=>x.SettlementId).OnDelete(DeleteBehavior.Restrict); b.Entity<PaymentAllocation>().HasOne(x=>x.Operation).WithMany().HasForeignKey(x=>x.OperationId).OnDelete(DeleteBehavior.Restrict); b.Entity<PaymentAllocation>().HasOne<User>().WithMany().HasForeignKey(x=>x.CreatedBy).OnDelete(DeleteBehavior.Restrict);
        b.Entity<DocumentType>(entity=>
        {
            entity.Property<string>("NormalizedCode").IsRequired().HasComputedColumnSql("upper(btrim(\"Code\"))",stored:true);
            entity.HasIndex("NormalizedCode").IsUnique();
            entity.ToTable(t=>t.HasCheckConstraint("CK_DocumentTypes_Code","char_length(btrim(\"Code\")) BETWEEN 1 AND 24"));
        });

        b.Entity<CashOperation>().HasOne(x=>x.Author).WithMany().HasForeignKey(x=>x.CreatedBy).OnDelete(DeleteBehavior.Restrict);
        b.Entity<CashOperation>().HasOne<Cashbox>().WithMany().HasForeignKey(x=>x.CashboxId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<CashOperation>().HasOne(x=>x.Category).WithMany().HasForeignKey(x=>x.CategoryId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<CashOperation>().HasOne(x=>x.Counterparty).WithMany().HasForeignKey(x=>x.CounterpartyId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<CashOperation>().HasOne<DocumentType>().WithMany().HasForeignKey(x=>x.DocumentTypeId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<CashOperation>().HasOne<CashShift>().WithMany().HasForeignKey(x=>x.ShiftId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<CashOperation>().HasOne<User>().WithMany().HasForeignKey(x=>x.PostedBy).OnDelete(DeleteBehavior.Restrict);
        b.Entity<CashOperation>().HasOne<CashOperation>().WithMany().HasForeignKey(x=>x.ReversalOfId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<CashOperation>().HasOne<CashOperation>().WithMany().HasForeignKey(x=>x.ReversalId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<CashOperation>().HasOne(x=>x.Transfer).WithMany().HasForeignKey(x=>x.TransferId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<CashOperation>().Property(x=>x.Version).IsConcurrencyToken();
        b.Entity<CashOperation>().Property(x=>x.Amount).HasPrecision(18,2);
        b.Entity<CashOperation>().HasIndex(x=>new{x.CreatedBy,x.RequestKey}).IsUnique();
        b.Entity<CashOperation>().HasIndex(x=>x.ReversalOfId).IsUnique().HasFilter("\"ReversalOfId\" IS NOT NULL");
        b.Entity<CashOperation>().HasIndex(x=>x.ReversalId).IsUnique().HasFilter("\"ReversalId\" IS NOT NULL");
        b.Entity<CashOperation>().HasIndex(x=>new{x.CashboxId,x.Date,x.PostingSeq});
        b.Entity<CashOperation>().HasIndex(x=>x.TransferId);
        b.Entity<CashOperation>().HasIndex(x=>new{x.CashboxId,x.DocumentNumber}).IsUnique().HasFilter("\"DocumentNumber\" IS NOT NULL");
        b.Entity<CashOperation>().ToTable(t=>
        {
            t.HasCheckConstraint("CK_Amount","\"Amount\" > 0 AND \"Amount\" <= 9999999999999999.99");
            t.HasCheckConstraint("CK_Type","\"Type\" IN ('income','expense')");
            t.HasCheckConstraint("CK_Operations_Status","\"Status\" IN ('draft','pending_approval','approved','rejected','posted')");
            t.HasCheckConstraint("CK_Operations_Approval","\"Status\" NOT IN ('approved') OR (\"ApprovedBy\" IS NOT NULL AND \"ApprovedBy\" <> \"CreatedBy\")");
            t.HasCheckConstraint("CK_Operations_PostingMetadata","(\"Status\"<>'posted' AND \"DocumentNumber\" IS NULL AND \"PostingSeq\" IS NULL AND \"PostedAt\" IS NULL AND \"PostedBy\" IS NULL) OR (\"Status\"='posted' AND \"DocumentNumber\" IS NOT NULL AND \"PostingSeq\" IS NOT NULL AND \"PostedAt\" IS NOT NULL AND \"PostedBy\" IS NOT NULL)");
            t.HasCheckConstraint("CK_Operations_Reversal","\"IsReversal\" = (\"ReversalOfId\" IS NOT NULL) AND (NOT \"IsReversal\" OR nullif(btrim(\"ReversalReason\"),'') IS NOT NULL)");
        });

        b.Entity<DocumentSequence>().HasKey(x=>new{x.CashboxId,x.Type,x.Year});
        b.Entity<DocumentSequence>().HasOne<Cashbox>().WithMany().HasForeignKey(x=>x.CashboxId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<DocumentSequence>().ToTable(t=>t.HasCheckConstraint("CK_Sequences_Values","\"Type\" IN ('income','expense') AND \"Year\" BETWEEN 1 AND 9999 AND \"LastNumber\" >= 0"));
        b.Entity<CashShift>().HasIndex(x=>new{x.CashboxId,x.Date}).IsUnique();
        b.Entity<CashShift>().HasOne<Cashbox>().WithMany().HasForeignKey(x=>x.CashboxId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<CashShift>().Property(x=>x.OpeningBalance).HasPrecision(18,2);
        b.Entity<CashShift>().Property(x=>x.ClosingBalance).HasPrecision(18,2);
        b.Entity<CashShift>().Property(x=>x.ClosingDifference).HasPrecision(18,2);
        b.Entity<CashShift>().HasOne<User>().WithMany().HasForeignKey(x=>x.OpenedBy).OnDelete(DeleteBehavior.Restrict);
        b.Entity<CashShift>().HasOne<User>().WithMany().HasForeignKey(x=>x.ClosedBy).OnDelete(DeleteBehavior.Restrict);
        b.Entity<CashShift>().ToTable(t=>{t.HasCheckConstraint("CK_CashShifts_Status","\"Status\" IN ('open','closed')");t.HasCheckConstraint("CK_CashShifts_DifferenceStatus","\"DifferenceStatus\" IN ('none','pending','approved','rejected')");});
        b.Entity<CashShift>().HasIndex(x=>x.Number).IsUnique().HasFilter("\"Number\" IS NOT NULL");
        b.Entity<CashShift>().HasOne<User>().WithMany().HasForeignKey(x=>x.DifferenceReviewedBy).OnDelete(DeleteBehavior.Restrict);
        b.Entity<CashTransfer>().Property(x=>x.Amount).HasPrecision(18,2);
        b.Entity<CashTransfer>().HasIndex(x=>new{x.CreatedBy,x.RequestKey}).IsUnique();
        b.Entity<CashTransfer>().HasIndex(x=>x.Number).IsUnique().HasFilter("\"Number\" IS NOT NULL");
        b.Entity<CashTransfer>().HasOne<Cashbox>().WithMany().HasForeignKey(x=>x.SourceCashboxId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<CashTransfer>().HasOne<Cashbox>().WithMany().HasForeignKey(x=>x.TargetCashboxId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<CashTransfer>().HasOne<CashOperation>().WithMany().HasForeignKey(x=>x.SourceOperationId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<CashTransfer>().HasOne<CashOperation>().WithMany().HasForeignKey(x=>x.TargetOperationId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<CashTransfer>().ToTable(t=>t.HasCheckConstraint("CK_CashTransfers_Values","\"SourceCashboxId\" <> \"TargetCashboxId\" AND \"Amount\" > 0"));
        b.Entity<RepresentativeReceipt>().HasOne<CashOperation>().WithMany().HasForeignKey(x=>x.OperationId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<RepresentativeReceipt>().HasIndex(x=>x.OperationId).IsUnique();
        b.Entity<RepresentativeReceipt>().HasOne<User>().WithMany().HasForeignKey(x=>x.RepresentativeId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<RepresentativeReceipt>().HasOne<Cashbox>().WithMany().HasForeignKey(x=>x.CashboxId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<RepresentativeReceipt>().Property(x=>x.Amount).HasPrecision(18,2); b.Entity<RepresentativeReceipt>().HasIndex(x=>new{x.CreatedBy,x.RequestKey}).IsUnique(); b.Entity<RepresentativeReceipt>().HasOne(x=>x.Counterparty).WithMany().HasForeignKey(x=>x.CounterpartyId).OnDelete(DeleteBehavior.Restrict); b.Entity<RepresentativeReceipt>().ToTable(t=>{t.HasCheckConstraint("CK_RepresentativeReceipts_Amount","\"Amount\" > 0");t.HasCheckConstraint("CK_RepresentativeReceipts_Status","\"Status\" IN ('collected','handed_over','accepted','cancelled')");t.HasCheckConstraint("CK_RepresentativeReceipts_Basis","\"BasisType\" IN ('order','delivery','return','manual')");});
    }
}
