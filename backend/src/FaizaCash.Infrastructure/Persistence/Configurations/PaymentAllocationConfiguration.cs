using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations;

internal sealed class PaymentAllocationConfiguration : IEntityTypeConfiguration<PaymentAllocation>
{
    public void Configure(EntityTypeBuilder<PaymentAllocation> builder)
    {
        // Платёж — либо кассовый документ, либо банковская строка (V10).
        builder.ToTable(t => t.HasCheckConstraint("CK_PaymentAllocations_Source", "(\"OperationId\" IS NULL) <> (\"BankTransactionId\" IS NULL)"));
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.HasIndex(x => new { x.SettlementId, x.OperationId }).IsUnique();
        builder
            .HasOne(x => x.Settlement)
            .WithMany(x => x.Allocations)
            .HasForeignKey(x => x.SettlementId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.SettlementId, x.BankTransactionId }).IsUnique();
        builder.HasOne(x => x.Operation).WithMany().HasForeignKey(x => x.OperationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.BankTransaction).WithMany().HasForeignKey(x => x.BankTransactionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.Restrict);
    }
}
