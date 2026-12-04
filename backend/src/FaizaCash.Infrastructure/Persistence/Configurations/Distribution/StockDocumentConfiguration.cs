using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations.Distribution;

internal sealed class StockDocumentConfiguration : IEntityTypeConfiguration<StockDocument>
{
    public void Configure(EntityTypeBuilder<StockDocument> b)
    {
        b.ToTable("DistStockDocuments",t=>{t.HasCheckConstraint("CK_DistStockDocuments_Kind","\"Kind\" IN ('receipt','transfer','writeoff','count','state_change')");t.HasCheckConstraint("CK_DistStockDocuments_Status","\"Status\" IN ('draft','posted','in_transit','received','reversed','cancelled')");t.HasCheckConstraint("CK_DistStockDocuments_Target","(\"Kind\" = 'transfer') = (\"TargetWarehouseId\" IS NOT NULL)");});
        b.Property(x=>x.Number).HasMaxLength(40);b.Property(x=>x.Kind).HasMaxLength(16);b.Property(x=>x.Status).HasMaxLength(12);b.Property(x=>x.Reason).HasMaxLength(500);b.Property(x=>x.SourceType).HasMaxLength(30);b.HasIndex(x=>new{x.SourceType,x.SourceId});b.HasIndex(x=>x.Number).IsUnique();b.HasIndex(x=>new{x.CreatedBy,x.RequestKey}).IsUnique();b.HasIndex(x=>new{x.Status,x.Date});
        b.HasOne(x=>x.Warehouse).WithMany().HasForeignKey(x=>x.WarehouseId).OnDelete(DeleteBehavior.Restrict);b.HasOne<Warehouse>().WithMany().HasForeignKey(x=>x.TargetWarehouseId).OnDelete(DeleteBehavior.Restrict);b.HasOne<StockDocument>().WithMany().HasForeignKey(x=>x.CorrectsDocumentId).OnDelete(DeleteBehavior.Restrict);b.HasOne<User>().WithMany().HasForeignKey(x=>x.CreatedBy).OnDelete(DeleteBehavior.Restrict);b.HasOne<User>().WithMany().HasForeignKey(x=>x.PostedBy).OnDelete(DeleteBehavior.Restrict);
    }
}
