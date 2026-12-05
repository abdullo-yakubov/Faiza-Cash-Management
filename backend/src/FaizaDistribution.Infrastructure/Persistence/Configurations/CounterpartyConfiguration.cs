using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations;

internal sealed class CounterpartyConfiguration : IEntityTypeConfiguration<Counterparty>
{
    public void Configure(EntityTypeBuilder<Counterparty> builder)
    {
        builder
            .ToTable(t => t.HasCheckConstraint("CK_Counterparties_Kind", "\"Kind\" IN ('client','supplier','employee','other')"));
    }
}
