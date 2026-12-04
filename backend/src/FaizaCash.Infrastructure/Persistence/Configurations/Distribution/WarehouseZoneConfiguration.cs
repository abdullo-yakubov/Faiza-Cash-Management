using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations.Distribution;

internal sealed class WarehouseZoneConfiguration : IEntityTypeConfiguration<WarehouseZone>
{
    public void Configure(EntityTypeBuilder<WarehouseZone> b)
    {
        b.ToTable("DistWarehouseZones",t=>{t.HasCheckConstraint("CK_DistWarehouseZones_Storage","\"StorageCondition\" IN ('dry','chilled','frozen')");t.HasCheckConstraint("CK_DistWarehouseZones_Kind","\"Kind\" IN ('receiving','storage','shipping','quarantine')");});
        b.Property(x=>x.Code).HasMaxLength(30);b.Property(x=>x.Name).HasMaxLength(120);b.Property(x=>x.StorageCondition).HasMaxLength(12);b.Property(x=>x.Kind).HasMaxLength(12);b.HasIndex(x=>new{x.WarehouseId,x.Code}).IsUnique();b.HasOne(x=>x.Warehouse).WithMany().HasForeignKey(x=>x.WarehouseId).OnDelete(DeleteBehavior.Restrict);
    }
}
