using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations.Distribution;

// Логистика V10 (Agent 02): автопарк, водители, рейсы и расходы ТС.

internal sealed class VehicleConfiguration : IEntityTypeConfiguration<Vehicle>
{
    public void Configure(EntityTypeBuilder<Vehicle> b)
    {
        b.ToTable("DistVehicles", t => t.HasCheckConstraint("CK_DistVehicles_Capacity", "\"CapacityKg\" > 0"));
        b.Property(x => x.PlateNumber).HasMaxLength(20); b.Property(x => x.Model).HasMaxLength(120); b.Property(x => x.CapacityKg).HasPrecision(18, 3);
        b.HasIndex(x => x.PlateNumber).IsUnique();
        b.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class DriverConfiguration : IEntityTypeConfiguration<Driver>
{
    public void Configure(EntityTypeBuilder<Driver> b)
    {
        b.ToTable("DistDrivers");
        b.Property(x => x.FullName).HasMaxLength(160); b.Property(x => x.Phone).HasMaxLength(40); b.Property(x => x.LicenseNumber).HasMaxLength(40);
        b.HasIndex(x => x.LicenseNumber).IsUnique();
        b.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class DeliveryTripConfiguration : IEntityTypeConfiguration<DeliveryTrip>
{
    public void Configure(EntityTypeBuilder<DeliveryTrip> b)
    {
        b.ToTable("DistDeliveryTrips", t =>
        {
            t.HasCheckConstraint("CK_DistDeliveryTrips_Status", "\"Status\" IN ('planned','loading','in_progress','completed','cancelled')");
            t.HasCheckConstraint("CK_DistDeliveryTrips_Odometer", "\"EndOdometer\" IS NULL OR \"StartOdometer\" IS NULL OR \"EndOdometer\" >= \"StartOdometer\"");
        });
        b.Property(x => x.Number).HasMaxLength(40); b.Property(x => x.Status).HasMaxLength(12); b.Property(x => x.Route).HasMaxLength(500); b.Property(x => x.Note).HasMaxLength(500);
        b.HasIndex(x => x.Number).IsUnique(); b.HasIndex(x => new { x.CreatedBy, x.RequestKey }).IsUnique(); b.HasIndex(x => new { x.BranchId, x.Date });
        b.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Vehicle).WithMany().HasForeignKey(x => x.VehicleId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Driver).WithMany().HasForeignKey(x => x.DriverId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class VehicleExpenseConfiguration : IEntityTypeConfiguration<VehicleExpense>
{
    public void Configure(EntityTypeBuilder<VehicleExpense> b)
    {
        b.ToTable("DistVehicleExpenses", t =>
        {
            t.HasCheckConstraint("CK_DistVehicleExpenses_Kind", "\"Kind\" IN ('fuel','maintenance','repair','other')");
            t.HasCheckConstraint("CK_DistVehicleExpenses_Status", "\"Status\" IN ('planned','done','cancelled')");
            t.HasCheckConstraint("CK_DistVehicleExpenses_Amount", "\"Amount\" >= 0 AND (\"Liters\" IS NULL OR \"Liters\" > 0)");
            t.HasCheckConstraint("CK_DistVehicleExpenses_Payment", "\"OperationId\" IS NULL OR \"BankTransactionId\" IS NULL");
        });
        b.Property(x => x.Kind).HasMaxLength(12); b.Property(x => x.Status).HasMaxLength(10); b.Property(x => x.Description).HasMaxLength(500);
        b.Property(x => x.Amount).HasPrecision(18, 2); b.Property(x => x.Liters).HasPrecision(18, 3);
        b.HasIndex(x => new { x.CreatedBy, x.RequestKey }).IsUnique(); b.HasIndex(x => new { x.VehicleId, x.Date });
        b.HasIndex(x => x.OperationId).IsUnique(); b.HasIndex(x => x.BankTransactionId).IsUnique();
        b.HasOne(x => x.Vehicle).WithMany().HasForeignKey(x => x.VehicleId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<DeliveryTrip>().WithMany().HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<CashOperation>().WithMany().HasForeignKey(x => x.OperationId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<BankTransaction>().WithMany().HasForeignKey(x => x.BankTransactionId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.Restrict);
    }
}
