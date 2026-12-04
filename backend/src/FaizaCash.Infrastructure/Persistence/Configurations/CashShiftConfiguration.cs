using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations;

internal sealed class CashShiftConfiguration : IEntityTypeConfiguration<CashShift>
{
    public void Configure(EntityTypeBuilder<CashShift> builder)
    {
        builder.HasIndex(x => new { x.CashboxId, x.Date }).IsUnique();
        builder.HasOne<Cashbox>().WithMany().HasForeignKey(x => x.CashboxId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(x => x.OpeningBalance).HasPrecision(18, 2);
        builder.Property(x => x.ClosingBalance).HasPrecision(18, 2);
        builder.Property(x => x.ClosingDifference).HasPrecision(18, 2);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.OpenedBy).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.ClosedBy).OnDelete(DeleteBehavior.Restrict);
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_CashShifts_Status", "\"Status\" IN ('open','closed')");
            t.HasCheckConstraint("CK_CashShifts_DifferenceStatus", "\"DifferenceStatus\" IN ('none','pending','approved','rejected')");
        });
        builder.HasIndex(x => x.Number).IsUnique().HasFilter("\"Number\" IS NOT NULL");
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.DifferenceReviewedBy).OnDelete(DeleteBehavior.Restrict);
    }
}
