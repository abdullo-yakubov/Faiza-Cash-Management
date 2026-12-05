using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations.Distribution;

// Продажи V10 (Agent 02): CHECK-ограничения — последний рубеж инвариантов (резерв и отгрузка не больше заказа,
// возврат не больше отгрузки), уникальные (CreatedBy, RequestKey) — идемпотентность, Restrict — история не удаляется.

internal sealed class SalesOrderConfiguration : IEntityTypeConfiguration<SalesOrder>
{
    public void Configure(EntityTypeBuilder<SalesOrder> b)
    {
        b.ToTable("DistSalesOrders", t =>
        {
            t.HasCheckConstraint("CK_DistSalesOrders_Status", "\"Status\" IN ('draft','confirmed','reserved','partially_shipped','shipped','delivered','closed','cancelled')");
            t.HasCheckConstraint("CK_DistSalesOrders_Total", "\"TotalAmount\" >= 0");
            t.HasCheckConstraint("CK_DistSalesOrders_SalesMode", "\"SalesMode\" IN ('pre_selling','van_selling')");
        });
        b.Property(x => x.SalesMode).HasMaxLength(12).HasDefaultValue("pre_selling");
        b.Property(x => x.Number).HasMaxLength(40); b.Property(x => x.Status).HasMaxLength(20); b.Property(x => x.Note).HasMaxLength(500); b.Property(x => x.CancelReason).HasMaxLength(500);
        b.Property(x => x.TotalAmount).HasPrecision(18, 2); b.Property(x => x.Version).IsConcurrencyToken();
        b.HasIndex(x => x.Number).IsUnique(); b.HasIndex(x => new { x.CreatedBy, x.RequestKey }).IsUnique(); b.HasIndex(x => new { x.CustomerId, x.Status }); b.HasIndex(x => new { x.WarehouseId, x.Status });
        b.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Warehouse).WithMany().HasForeignKey(x => x.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<PriceList>().WithMany().HasForeignKey(x => x.PriceListId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.RepresentativeId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.ConfirmedBy).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Lines).WithOne(x => x.SalesOrder).HasForeignKey(x => x.SalesOrderId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SalesOrderLineConfiguration : IEntityTypeConfiguration<SalesOrderLine>
{
    public void Configure(EntityTypeBuilder<SalesOrderLine> b)
    {
        b.ToTable("DistSalesOrderLines", t =>
        {
            t.HasCheckConstraint("CK_DistSalesOrderLines_Quantity", "\"Quantity\" > 0 AND \"ShippedQuantity\" >= 0 AND \"ShippedQuantity\" <= \"Quantity\" AND \"ReservedQuantity\" >= 0 AND \"ReservedQuantity\" <= \"Quantity\" - \"ShippedQuantity\" AND \"ReturnedQuantity\" >= 0 AND \"ReturnedQuantity\" <= \"ShippedQuantity\"");
            t.HasCheckConstraint("CK_DistSalesOrderLines_Price", "\"UnitPrice\" >= 0 AND \"DiscountPercent\" >= 0 AND \"DiscountPercent\" <= 100 AND \"Amount\" >= 0");
        });
        foreach (var p in new[] { nameof(SalesOrderLine.Quantity), nameof(SalesOrderLine.ReservedQuantity), nameof(SalesOrderLine.ShippedQuantity), nameof(SalesOrderLine.ReturnedQuantity) }) b.Property(p).HasPrecision(18, 3);
        b.Property(x => x.UnitPrice).HasPrecision(18, 2); b.Property(x => x.Amount).HasPrecision(18, 2); b.Property(x => x.DiscountPercent).HasPrecision(5, 2);
        b.HasIndex(x => new { x.SalesOrderId, x.ProductId }).IsUnique();
        b.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class StockReservationConfiguration : IEntityTypeConfiguration<StockReservation>
{
    public void Configure(EntityTypeBuilder<StockReservation> b)
    {
        b.ToTable("DistStockReservations", t =>
        {
            t.HasCheckConstraint("CK_DistStockReservations_Quantity", "\"Quantity\" > 0 AND \"ConsumedQuantity\" >= 0 AND \"ConsumedQuantity\" <= \"Quantity\"");
            t.HasCheckConstraint("CK_DistStockReservations_Status", "\"Status\" IN ('active','consumed','released')");
        });
        b.Property(x => x.Quantity).HasPrecision(18, 3); b.Property(x => x.ConsumedQuantity).HasPrecision(18, 3); b.Property(x => x.Status).HasMaxLength(10);
        b.HasIndex(x => new { x.StockBalanceId, x.Status }); b.HasIndex(x => new { x.SalesOrderLineId, x.Status });
        b.HasOne(x => x.SalesOrderLine).WithMany().HasForeignKey(x => x.SalesOrderLineId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.StockBalance).WithMany().HasForeignKey(x => x.StockBalanceId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ShipmentConfiguration : IEntityTypeConfiguration<Shipment>
{
    public void Configure(EntityTypeBuilder<Shipment> b)
    {
        b.ToTable("DistShipments", t =>
        {
            t.HasCheckConstraint("CK_DistShipments_Status", "\"Status\" IN ('posted','delivered','returned')");
            t.HasCheckConstraint("CK_DistShipments_Delivery", "(\"Status\" = 'delivered') <= (\"DeliveredAt\" IS NOT NULL AND \"DeliveredBy\" IS NOT NULL)");
            t.HasCheckConstraint("CK_DistShipments_Amount", "\"Amount\" >= 0 AND \"WeightKg\" >= 0");
        });
        b.Property(x => x.Number).HasMaxLength(40); b.Property(x => x.Status).HasMaxLength(12); b.Property(x => x.ReceivedByName).HasMaxLength(160); b.Property(x => x.DeliveryNote).HasMaxLength(500);
        b.Property(x => x.Amount).HasPrecision(18, 2); b.Property(x => x.WeightKg).HasPrecision(18, 3);
        b.HasIndex(x => x.Number).IsUnique(); b.HasIndex(x => new { x.CreatedBy, x.RequestKey }).IsUnique(); b.HasIndex(x => new { x.SalesOrderId }); b.HasIndex(x => new { x.TripId }); b.HasIndex(x => new { x.Status, x.Date });
        b.HasOne(x => x.SalesOrder).WithMany().HasForeignKey(x => x.SalesOrderId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Warehouse>().WithMany().HasForeignKey(x => x.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Settlement>().WithMany().HasForeignKey(x => x.SettlementId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Trip).WithMany(x => x.Shipments).HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.DeliveredBy).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Lines).WithOne(x => x.Shipment).HasForeignKey(x => x.ShipmentId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ShipmentLineConfiguration : IEntityTypeConfiguration<ShipmentLine>
{
    public void Configure(EntityTypeBuilder<ShipmentLine> b)
    {
        b.ToTable("DistShipmentLines", t => t.HasCheckConstraint("CK_DistShipmentLines_Quantity", "\"Quantity\" > 0 AND \"ReturnedQuantity\" >= 0 AND \"ReturnedQuantity\" <= \"Quantity\" AND \"Amount\" >= 0"));
        b.Property(x => x.Quantity).HasPrecision(18, 3); b.Property(x => x.ReturnedQuantity).HasPrecision(18, 3); b.Property(x => x.Amount).HasPrecision(18, 2);
        b.HasOne<SalesOrderLine>().WithMany().HasForeignKey(x => x.SalesOrderLineId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<StockLot>().WithMany().HasForeignKey(x => x.LotId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<StorageLocation>().WithMany().HasForeignKey(x => x.LocationId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CustomerReturnConfiguration : IEntityTypeConfiguration<CustomerReturn>
{
    public void Configure(EntityTypeBuilder<CustomerReturn> b)
    {
        b.ToTable("DistCustomerReturns", t => t.HasCheckConstraint("CK_DistCustomerReturns_Amount", "\"Amount\" >= 0"));
        b.Property(x => x.Number).HasMaxLength(40); b.Property(x => x.Reason).HasMaxLength(500); b.Property(x => x.Amount).HasPrecision(18, 2);
        b.HasIndex(x => x.Number).IsUnique(); b.HasIndex(x => new { x.CreatedBy, x.RequestKey }).IsUnique(); b.HasIndex(x => x.ShipmentId);
        b.HasOne(x => x.Shipment).WithMany().HasForeignKey(x => x.ShipmentId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Settlement>().WithMany().HasForeignKey(x => x.SettlementId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Lines).WithOne(x => x.CustomerReturn).HasForeignKey(x => x.CustomerReturnId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CustomerReturnLineConfiguration : IEntityTypeConfiguration<CustomerReturnLine>
{
    public void Configure(EntityTypeBuilder<CustomerReturnLine> b)
    {
        b.ToTable("DistCustomerReturnLines", t =>
        {
            t.HasCheckConstraint("CK_DistCustomerReturnLines_Quantity", "\"Quantity\" > 0 AND \"Amount\" >= 0");
            t.HasCheckConstraint("CK_DistCustomerReturnLines_State", "\"State\" IN ('available','quarantine','blocked')");
        });
        b.Property(x => x.Quantity).HasPrecision(18, 3); b.Property(x => x.Amount).HasPrecision(18, 2); b.Property(x => x.State).HasMaxLength(12);
        b.HasOne<ShipmentLine>().WithMany().HasForeignKey(x => x.ShipmentLineId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<StorageLocation>().WithMany().HasForeignKey(x => x.LocationId).OnDelete(DeleteBehavior.Restrict);
    }
}
