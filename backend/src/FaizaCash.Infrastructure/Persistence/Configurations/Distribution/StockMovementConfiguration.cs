using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations.Distribution;

internal sealed class StockMovementConfiguration : IEntityTypeConfiguration<StockMovement>
{
    public void Configure(EntityTypeBuilder<StockMovement> b)
    {
        b.ToTable("DistStockMovements",t=>t.HasCheckConstraint("CK_DistStockMovements_Quantity","\"Quantity\" <> 0"));b.Property(x=>x.Quantity).HasPrecision(18,3);b.Property(x=>x.DocumentType).HasMaxLength(30);b.Property(x=>x.DocumentNumber).HasMaxLength(40);b.Property(x=>x.State).HasMaxLength(12);b.Property(x=>x.Reason).HasMaxLength(500);
        b.HasIndex(x=>new{x.DocumentType,x.DocumentId});b.HasIndex(x=>new{x.WarehouseId,x.ProductId,x.CreatedAt});
        b.HasOne<Warehouse>().WithMany().HasForeignKey(x=>x.WarehouseId).OnDelete(DeleteBehavior.Restrict);b.HasOne<StorageLocation>().WithMany().HasForeignKey(x=>x.LocationId).OnDelete(DeleteBehavior.Restrict);b.HasOne<Product>().WithMany().HasForeignKey(x=>x.ProductId).OnDelete(DeleteBehavior.Restrict);b.HasOne<StockLot>().WithMany().HasForeignKey(x=>x.LotId).OnDelete(DeleteBehavior.Restrict);b.HasOne<User>().WithMany().HasForeignKey(x=>x.CreatedBy).OnDelete(DeleteBehavior.Restrict);
    }
}
