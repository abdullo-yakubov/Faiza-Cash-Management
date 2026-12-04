using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations;

internal sealed class ApprovalLimitConfiguration : IEntityTypeConfiguration<ApprovalLimit>
{
    public void Configure(EntityTypeBuilder<ApprovalLimit> builder)
    {
        builder.Property(x => x.Threshold).HasPrecision(18, 2);
        builder.Property(x => x.Role).HasMaxLength(40);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Category>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.Kind, x.Active });
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_ApprovalLimits_Kind", "\"Kind\" IN ('requirement','authority') AND \"Scope\" IN ('role','user','branch','category') AND \"Levels\" BETWEEN 1 AND 3 AND \"Threshold\" >= 0");
        });
    }
}
