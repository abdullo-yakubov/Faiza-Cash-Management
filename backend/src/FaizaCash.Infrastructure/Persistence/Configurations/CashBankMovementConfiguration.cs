using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations;

internal sealed class CashBankMovementConfiguration : IEntityTypeConfiguration<CashBankMovement>
{
    public void Configure(EntityTypeBuilder<CashBankMovement> builder)
    {
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.Number).HasMaxLength(40);
        builder.Property(x => x.Description).HasMaxLength(500);
        builder.HasOne<Cashbox>().WithMany().HasForeignKey(x => x.CashboxId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<BankAccount>().WithMany().HasForeignKey(x => x.BankAccountId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CashOperation>().WithMany().HasForeignKey(x => x.OperationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<BankTransaction>().WithMany().HasForeignKey(x => x.BankTransactionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.CreatedBy, x.RequestKey }).IsUnique();
        builder.HasIndex(x => x.Number).IsUnique();
        builder.HasIndex(x => x.OperationId).IsUnique().HasFilter("\"OperationId\" IS NOT NULL");
        builder.ToTable(t => t.HasCheckConstraint("CK_CashBankMovements_Values", "\"Direction\" IN ('deposit','withdrawal') AND \"Amount\" > 0"));
    }
}
