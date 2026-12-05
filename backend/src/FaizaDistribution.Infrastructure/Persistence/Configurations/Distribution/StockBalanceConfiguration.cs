using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations.Distribution;

internal sealed class StockBalanceConfiguration : IEntityTypeConfiguration<StockBalance>
{
    public void Configure(EntityTypeBuilder<StockBalance> b)
    {
        b.ToTable("DistStockBalances",t=>{t.HasCheckConstraint("CK_DistStockBalances_State","\"State\" IN ('available','quarantine','blocked')");t.HasCheckConstraint("CK_DistStockBalances_Quantities","\"OnHand\" >= 0 AND \"Reserved\" >= 0 AND \"Reserved\" <= \"OnHand\" AND (\"State\" = 'available' OR \"Reserved\" = 0)");});
        b.Property(x=>x.OnHand).HasPrecision(18,3);b.Property(x=>x.Reserved).HasPrecision(18,3);b.Property(x=>x.State).HasMaxLength(12);b.HasIndex(x=>new{x.LocationId,x.LotId,x.State}).IsUnique();b.HasIndex(x=>new{x.WarehouseId,x.ProductId});
        b.HasOne<Warehouse>().WithMany().HasForeignKey(x=>x.WarehouseId).OnDelete(DeleteBehavior.Restrict);b.HasOne(x=>x.Location).WithMany().HasForeignKey(x=>x.LocationId).OnDelete(DeleteBehavior.Restrict);b.HasOne(x=>x.Product).WithMany().HasForeignKey(x=>x.ProductId).OnDelete(DeleteBehavior.Restrict);b.HasOne(x=>x.Lot).WithMany().HasForeignKey(x=>x.LotId).OnDelete(DeleteBehavior.Restrict);
    }
}
