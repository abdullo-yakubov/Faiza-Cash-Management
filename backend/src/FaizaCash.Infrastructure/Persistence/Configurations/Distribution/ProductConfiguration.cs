using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations.Distribution;

internal sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> b)
    {
        b.ToTable("DistProducts",t=>{t.HasCheckConstraint("CK_DistProducts_Storage","\"StorageCondition\" IN ('dry','chilled','frozen')");t.HasCheckConstraint("CK_DistProducts_Numbers","\"MinStock\" >= 0 AND \"WeightKg\" >= 0 AND (\"ShelfLifeDays\" IS NULL OR \"ShelfLifeDays\" > 0)");});
        b.Property(x=>x.Sku).HasMaxLength(40);b.Property(x=>x.Name).HasMaxLength(200);b.Property(x=>x.Barcode).HasMaxLength(32);b.Property(x=>x.BaseUnit).HasMaxLength(12);b.Property(x=>x.StorageCondition).HasMaxLength(12);b.Property(x=>x.ImageUrl).HasMaxLength(500);b.Property(x=>x.ImageSource).HasMaxLength(500);
        b.Property(x=>x.MinStock).HasPrecision(18,3);b.Property(x=>x.WeightKg).HasPrecision(18,3);
        b.HasIndex(x=>x.Sku).IsUnique();b.HasIndex(x=>x.Barcode).IsUnique().HasFilter("\"Barcode\" IS NOT NULL");
        b.HasOne(x=>x.Brand).WithMany().HasForeignKey(x=>x.BrandId).OnDelete(DeleteBehavior.Restrict);b.HasOne(x=>x.Manufacturer).WithMany().HasForeignKey(x=>x.ManufacturerId).OnDelete(DeleteBehavior.Restrict);b.HasOne(x=>x.Category).WithMany().HasForeignKey(x=>x.CategoryId).OnDelete(DeleteBehavior.Restrict);
    }
}
