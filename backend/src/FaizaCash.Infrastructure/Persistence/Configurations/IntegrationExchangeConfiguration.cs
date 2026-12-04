using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations;

internal sealed class IntegrationExchangeConfiguration : IEntityTypeConfiguration<IntegrationExchange>
{
    public void Configure(EntityTypeBuilder<IntegrationExchange> builder)
    {
        builder.Property(x => x.System).HasMaxLength(40);
        builder.Property(x => x.EntityType).HasMaxLength(40);
        builder.Property(x => x.ExternalId).HasMaxLength(100);
        builder.Property(x => x.PayloadHash).HasMaxLength(64);
        builder.Property(x => x.Error).HasMaxLength(500);
        builder.HasIndex(x => new { x.System, x.EntityType, x.ExternalId }).IsUnique();
        builder.ToTable(t => t.HasCheckConstraint("CK_IntegrationExchanges_Status", "\"Status\" IN ('applied','conflict','rejected')"));
    }
}
