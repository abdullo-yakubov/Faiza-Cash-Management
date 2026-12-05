using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations.Distribution;

internal sealed class PriceListConfiguration : IEntityTypeConfiguration<PriceList>
{
    public void Configure(EntityTypeBuilder<PriceList> b)
    {
        b.ToTable("DistPriceLists",t=>t.HasCheckConstraint("CK_DistPriceLists_Kind","\"Kind\" IN ('purchase','sale')"));b.Property(x=>x.Code).HasMaxLength(30);b.Property(x=>x.Name).HasMaxLength(120);b.Property(x=>x.Kind).HasMaxLength(12);b.HasIndex(x=>x.Code).IsUnique();
    }
}
