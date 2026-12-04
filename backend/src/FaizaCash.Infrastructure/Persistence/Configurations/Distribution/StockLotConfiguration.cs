using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations.Distribution;

internal sealed class StockLotConfiguration : IEntityTypeConfiguration<StockLot>
{
    public void Configure(EntityTypeBuilder<StockLot> b)
    {
        b.ToTable("DistStockLots",t=>t.HasCheckConstraint("CK_DistStockLots_Dates","\"ExpiryDate\" IS NULL OR \"ProductionDate\" IS NULL OR \"ExpiryDate\" >= \"ProductionDate\""));b.Property(x=>x.LotNumber).HasMaxLength(60);
        b.HasIndex(x=>new{x.ProductId,x.LotNumber,x.ExpiryDate}).IsUnique().AreNullsDistinct(false);b.HasIndex(x=>x.ExpiryDate);b.HasOne(x=>x.Product).WithMany().HasForeignKey(x=>x.ProductId).OnDelete(DeleteBehavior.Restrict);b.HasOne<Counterparty>().WithMany().HasForeignKey(x=>x.SupplierId).OnDelete(DeleteBehavior.Restrict);
    }
}
