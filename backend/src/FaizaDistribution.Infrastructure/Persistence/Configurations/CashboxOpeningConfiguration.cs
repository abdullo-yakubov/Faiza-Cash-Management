using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations;

internal sealed class CashboxOpeningConfiguration : IEntityTypeConfiguration<CashboxOpening>
{
    public void Configure(EntityTypeBuilder<CashboxOpening> builder)
    {
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.Restrict);
    }
}
