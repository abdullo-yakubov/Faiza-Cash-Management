using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations;

internal sealed class IntegrationEventConfiguration : IEntityTypeConfiguration<IntegrationEvent>
{
    public void Configure(EntityTypeBuilder<IntegrationEvent> builder)
    {
        builder.Property(x => x.Type).HasMaxLength(40);
        builder.Property(x => x.EventId).HasDefaultValueSql("gen_random_uuid()");
        builder.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
        builder.HasIndex(x => x.EventId).IsUnique();
        builder.HasIndex(x => x.Sequence).IsUnique();
        builder.HasIndex(x => x.OperationId).IsUnique();
        builder.HasOne<CashOperation>().WithMany().HasForeignKey(x => x.OperationId).OnDelete(DeleteBehavior.Restrict);
        builder.ToTable(t => t.HasCheckConstraint("CK_IntegrationEvents_Type", "\"Type\" IN ('payment.posted','payment.reversed')"));
    }
}
