using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations.Distribution;

internal sealed class StockDocumentLineConfiguration : IEntityTypeConfiguration<StockDocumentLine>
{
    public void Configure(EntityTypeBuilder<StockDocumentLine> b)
    {
        b.ToTable("DistStockDocumentLines",t=>t.HasCheckConstraint("CK_DistStockDocumentLines_Quantity","\"Quantity\" >= 0 AND \"UnitQuantity\" >= 0 AND (\"CountedQuantity\" IS NULL OR \"CountedQuantity\" >= 0)"));b.Property(x=>x.Unit).HasMaxLength(12);b.Property(x=>x.TargetState).HasMaxLength(12);b.Property(x=>x.State).HasMaxLength(12);
        b.Property(x=>x.UnitQuantity).HasPrecision(18,3);b.Property(x=>x.Quantity).HasPrecision(18,3);b.Property(x=>x.ExpectedQuantity).HasPrecision(18,3);b.Property(x=>x.CountedQuantity).HasPrecision(18,3);
        b.HasOne(x=>x.Document).WithMany(x=>x.Lines).HasForeignKey(x=>x.DocumentId).OnDelete(DeleteBehavior.Restrict);b.HasOne<Product>().WithMany().HasForeignKey(x=>x.ProductId).OnDelete(DeleteBehavior.Restrict);b.HasOne<StockLot>().WithMany().HasForeignKey(x=>x.LotId).OnDelete(DeleteBehavior.Restrict);b.HasOne<StorageLocation>().WithMany().HasForeignKey(x=>x.LocationId).OnDelete(DeleteBehavior.Restrict);b.HasOne<StorageLocation>().WithMany().HasForeignKey(x=>x.TargetLocationId).OnDelete(DeleteBehavior.Restrict);
    }
}
