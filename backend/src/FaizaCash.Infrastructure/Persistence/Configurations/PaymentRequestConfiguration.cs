using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations;

internal sealed class PaymentRequestConfiguration : IEntityTypeConfiguration<PaymentRequest>
{
    public void Configure(EntityTypeBuilder<PaymentRequest> b)
    {
        b.ToTable("PaymentRequests", t =>
        {
            t.HasCheckConstraint("CK_PaymentRequests_Status", "\"Status\" IN ('draft','pending_approval','approved','rejected','posted','cancelled')");
            t.HasCheckConstraint("CK_PaymentRequests_Kind", "\"Kind\" IN ('payment','fee')");
            t.HasCheckConstraint("CK_PaymentRequests_Amount", "\"Amount\" > 0 AND \"RequiredApprovals\" BETWEEN 0 AND 3");
            t.HasCheckConstraint("CK_PaymentRequests_Posted", "(\"Status\" = 'posted') = (\"BankTransactionId\" IS NOT NULL)");
        });
        b.Property(x => x.Number).HasMaxLength(40); b.Property(x => x.Kind).HasMaxLength(10); b.Property(x => x.Status).HasMaxLength(20);
        b.Property(x => x.Description).HasMaxLength(500); b.Property(x => x.Reference).HasMaxLength(120); b.Property(x => x.RejectionReason).HasMaxLength(500);
        b.Property(x => x.Amount).HasPrecision(18, 2); b.Property(x => x.Version).IsConcurrencyToken();
        b.HasIndex(x => x.Number).IsUnique(); b.HasIndex(x => new { x.CreatedBy, x.RequestKey }).IsUnique(); b.HasIndex(x => x.BankTransactionId).IsUnique(); b.HasIndex(x => new { x.Status, x.Date });
        b.HasOne(x => x.BankAccount).WithMany().HasForeignKey(x => x.BankAccountId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Counterparty>().WithMany().HasForeignKey(x => x.CounterpartyId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Category>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Settlement>().WithMany().HasForeignKey(x => x.SettlementId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<BankTransaction>().WithMany().HasForeignKey(x => x.BankTransactionId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Decisions).WithOne(x => x.PaymentRequest).HasForeignKey(x => x.PaymentRequestId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PaymentRequestDecisionConfiguration : IEntityTypeConfiguration<PaymentRequestDecision>
{
    public void Configure(EntityTypeBuilder<PaymentRequestDecision> b)
    {
        b.ToTable("PaymentRequestDecisions", t => t.HasCheckConstraint("CK_PaymentRequestDecisions_Action", "\"Action\" IN ('submitted','approved_level','approved','rejected','cancelled','posted')"));
        b.Property(x => x.Action).HasMaxLength(20); b.Property(x => x.Reason).HasMaxLength(500); b.Property(x => x.Amount).HasPrecision(18, 2);
        b.HasIndex(x => new { x.PaymentRequestId, x.Id });
        b.HasOne<User>().WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.Restrict);
    }
}
