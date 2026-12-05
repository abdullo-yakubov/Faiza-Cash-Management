using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations.Distribution;

internal sealed class BrandConfiguration : IEntityTypeConfiguration<Brand>
{
    public void Configure(EntityTypeBuilder<Brand> b)
    {
        b.ToTable("DistBrands");b.Property(x=>x.Name).HasMaxLength(120);b.HasIndex(x=>x.Name).IsUnique();
        b.HasOne(x=>x.Manufacturer).WithMany().HasForeignKey(x=>x.ManufacturerId).OnDelete(DeleteBehavior.Restrict);
    }
}
