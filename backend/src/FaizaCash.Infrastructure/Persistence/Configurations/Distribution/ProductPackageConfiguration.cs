using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations.Distribution;

internal sealed class ProductPackageConfiguration : IEntityTypeConfiguration<ProductPackage>
{
    public void Configure(EntityTypeBuilder<ProductPackage> b)
    {
        b.ToTable("DistProductPackages",t=>t.HasCheckConstraint("CK_DistProductPackages_Factor","\"Factor\" > 0"));b.Property(x=>x.Unit).HasMaxLength(12);b.Property(x=>x.Name).HasMaxLength(60);b.Property(x=>x.Barcode).HasMaxLength(32);b.Property(x=>x.Factor).HasPrecision(18,3);
        b.HasIndex(x=>new{x.ProductId,x.Unit}).IsUnique();b.HasIndex(x=>x.Barcode).IsUnique().HasFilter("\"Barcode\" IS NOT NULL");b.HasOne(x=>x.Product).WithMany(x=>x.Packages).HasForeignKey(x=>x.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}
