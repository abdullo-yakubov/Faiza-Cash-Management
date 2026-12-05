using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations;

internal sealed class AuditEventConfiguration : IEntityTypeConfiguration<AuditEvent>
{
    public void Configure(EntityTypeBuilder<AuditEvent> builder)
    {
        builder.HasIndex(x => new { x.Entity, x.EntityId });
        builder.HasIndex(x => x.UserId);
        builder.HasIndex(x => x.CashboxId);
        builder.HasIndex(x => x.Action);
        builder.ToTable(t => t.HasCheckConstraint("CK_AuditEvents_Result", "\"Result\" IN ('success','denied','failed')"));
        builder.HasIndex(x => x.CreatedAt);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.SetNull);
    }
}
