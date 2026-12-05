using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations;

internal sealed class OperationApprovalConfiguration : IEntityTypeConfiguration<OperationApproval>
{
    public void Configure(EntityTypeBuilder<OperationApproval> builder)
    {
        builder.HasOne<CashOperation>().WithMany().HasForeignKey(x => x.OperationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => x.OperationId);
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder
            .ToTable(t => t.HasCheckConstraint("CK_OperationApprovals_Action", "\"Action\" IN ('submitted','approved','rejected')"));
    }
}
