using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations;

internal sealed class RepresentativeReceiptConfiguration : IEntityTypeConfiguration<RepresentativeReceipt>
{
    public void Configure(EntityTypeBuilder<RepresentativeReceipt> builder)
    {
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.CancelledBy).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CashOperation>().WithMany().HasForeignKey(x => x.OperationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => x.OperationId).IsUnique();
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.RepresentativeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Cashbox>().WithMany().HasForeignKey(x => x.CashboxId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.HasIndex(x => new { x.CreatedBy, x.RequestKey }).IsUnique();
        builder.HasOne(x => x.Counterparty).WithMany().HasForeignKey(x => x.CounterpartyId).OnDelete(DeleteBehavior.Restrict);
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_RepresentativeReceipts_Amount", "\"Amount\" > 0");
            t.HasCheckConstraint("CK_RepresentativeReceipts_Status", "\"Status\" IN ('collected','handed_over','accepted','cancelled')");
            t.HasCheckConstraint("CK_RepresentativeReceipts_Basis", "\"BasisType\" IN ('order','delivery','return','manual')");
        });
    }
}
