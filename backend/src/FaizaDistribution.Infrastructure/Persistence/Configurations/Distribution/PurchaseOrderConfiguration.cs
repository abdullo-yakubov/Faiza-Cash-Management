using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations.Distribution;

internal sealed class PurchaseOrderConfiguration : IEntityTypeConfiguration<PurchaseOrder>
{
    public void Configure(EntityTypeBuilder<PurchaseOrder> b)
    {
        b.ToTable("DistPurchaseOrders", t => t.HasCheckConstraint("CK_DistPurchaseOrders_Status", "\"Status\" IN ('draft','ordered','partial','received','cancelled')"));
        b.HasKey(x => x.Id); b.Property(x => x.Number).HasMaxLength(40).IsRequired(); b.Property(x => x.Status).HasMaxLength(12).IsRequired(); b.Property(x => x.Note).HasMaxLength(500);
        b.HasIndex(x => x.Number).IsUnique(); b.HasIndex(x => new { x.CreatedBy, x.RequestKey }).IsUnique();
        b.HasOne(x => x.Supplier).WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Warehouse).WithMany().HasForeignKey(x => x.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Lines).WithOne(x => x.PurchaseOrder).HasForeignKey(x => x.PurchaseOrderId).OnDelete(DeleteBehavior.Cascade);
        b.Property(x => x.OrderDate).HasColumnType("date"); b.Property(x => x.ExpectedDate).HasColumnType("date");
    }
}

internal sealed class PurchaseOrderLineConfiguration : IEntityTypeConfiguration<PurchaseOrderLine>
{
    public void Configure(EntityTypeBuilder<PurchaseOrderLine> b)
    {
        b.ToTable("DistPurchaseOrderLines", t => t.HasCheckConstraint("CK_DistPurchaseOrderLines_Quantity", "\"OrderedQuantity\" > 0 AND \"ReceivedQuantity\" >= 0 AND \"ReceivedQuantity\" <= \"OrderedQuantity\"")); b.HasKey(x => x.Id);
        b.Property(x => x.OrderedQuantity).HasPrecision(18, 3); b.Property(x => x.ReceivedQuantity).HasPrecision(18, 3); b.Property(x => x.UnitPrice).HasPrecision(18, 2);
        b.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.PurchaseOrderId, x.ProductId }).IsUnique();
    }
}
