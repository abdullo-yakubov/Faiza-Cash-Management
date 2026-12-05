using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations.Distribution;

internal sealed class WarehouseConfiguration : IEntityTypeConfiguration<Warehouse>
{
    public void Configure(EntityTypeBuilder<Warehouse> b)
    {
        b.ToTable("DistWarehouses",t=>{t.HasCheckConstraint("CK_DistWarehouses_Kind","(\"Kind\" = 'stationary' AND \"VehicleId\" IS NULL) OR (\"Kind\" = 'vehicle' AND \"VehicleId\" IS NOT NULL)");});b.Property(x=>x.Kind).HasMaxLength(12).HasDefaultValue("stationary");b.HasOne<Vehicle>().WithMany().HasForeignKey(x=>x.VehicleId).OnDelete(DeleteBehavior.Restrict);b.HasIndex(x=>x.VehicleId).IsUnique().HasFilter("\"VehicleId\" IS NOT NULL");b.Property(x=>x.Code).HasMaxLength(30);b.Property(x=>x.Name).HasMaxLength(120);b.HasIndex(x=>x.Code).IsUnique();b.HasOne(x=>x.Branch).WithMany().HasForeignKey(x=>x.BranchId).OnDelete(DeleteBehavior.Restrict);
    }
}
