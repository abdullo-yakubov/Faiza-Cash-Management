using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations;

internal sealed class CashTransitConfiguration : IEntityTypeConfiguration<CashTransit>
{
    public void Configure(EntityTypeBuilder<CashTransit> builder)
    {
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.ReceivedAmount).HasPrecision(18, 2);
        builder.Property(x => x.ShortageAmount).HasPrecision(18, 2);
        builder.Property(x => x.Number).HasMaxLength(40);
        builder.Property(x => x.Description).HasMaxLength(500);
        builder.Property(x => x.DiscrepancyNote).HasMaxLength(500);
        builder.Property(x => x.ResolutionNote).HasMaxLength(500);
        builder.HasOne<Cashbox>().WithMany().HasForeignKey(x => x.SourceCashboxId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Cashbox>().WithMany().HasForeignKey(x => x.TargetCashboxId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<BankAccount>().WithMany().HasForeignKey(x => x.TargetBankAccountId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.CourierId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CashOperation>().WithMany().HasForeignKey(x => x.DispatchOperationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CashOperation>().WithMany().HasForeignKey(x => x.ReceiveOperationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CashOperation>().WithMany().HasForeignKey(x => x.ReturnOperationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<BankTransaction>().WithMany().HasForeignKey(x => x.ReceiveBankTransactionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.CreatedBy, x.RequestKey }).IsUnique();
        builder.HasIndex(x => x.Number).IsUnique();
        builder.HasIndex(x => x.Status);
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_CashTransits_Status", "\"Status\" IN ('in_transit','received','discrepancy','resolved','returned')");
            t.HasCheckConstraint("CK_CashTransits_Target", "(\"Kind\"='cash_to_cash' AND \"TargetCashboxId\" IS NOT NULL AND \"TargetBankAccountId\" IS NULL AND \"TargetCashboxId\" <> \"SourceCashboxId\") OR (\"Kind\"='collection' AND \"TargetBankAccountId\" IS NOT NULL AND \"TargetCashboxId\" IS NULL)");
            // Инвариант денег в пути: отправлено = принято + недостача (после приёма), до приёма ничего не принято.
            t.HasCheckConstraint("CK_CashTransits_Amounts", "\"Amount\" > 0 AND (\"Status\" IN ('in_transit','returned') AND \"ReceivedAmount\" IS NULL AND \"ShortageAmount\" IS NULL OR \"Status\" IN ('received','discrepancy','resolved') AND \"ReceivedAmount\" > 0 AND \"ReceivedAmount\" + coalesce(\"ShortageAmount\",0) = \"Amount\")");
        });
    }
}
