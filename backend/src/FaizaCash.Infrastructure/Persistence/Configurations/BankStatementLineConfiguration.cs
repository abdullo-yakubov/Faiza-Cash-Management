using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations;

internal sealed class BankStatementLineConfiguration : IEntityTypeConfiguration<BankStatementLine>
{
    public void Configure(EntityTypeBuilder<BankStatementLine> builder)
    {
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.Description).HasMaxLength(500);
        builder.Property(x => x.Reference).HasMaxLength(120);
        builder.Property(x => x.CounterpartyName).HasMaxLength(200);
        builder.Property(x => x.Hash).HasMaxLength(64);
        builder.Property(x => x.Note).HasMaxLength(500);
        builder.HasOne<BankStatementImport>().WithMany().HasForeignKey(x => x.ImportId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<BankAccount>().WithMany().HasForeignKey(x => x.BankAccountId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<BankTransaction>().WithMany().HasForeignKey(x => x.BankTransactionId).OnDelete(DeleteBehavior.Restrict);
        // Повторная загрузка той же строки невозможна даже при гонке двух импортов.
        builder.HasIndex(x => new { x.BankAccountId, x.Hash }).IsUnique();
        // Одна банковская строка сопоставляется не больше чем с одной строкой выписки.
        builder.HasIndex(x => x.BankTransactionId).IsUnique().HasFilter("\"BankTransactionId\" IS NOT NULL");
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_BankStatementLines_Status", "\"Status\" IN ('unmatched','matched','ignored') AND ((\"Status\"='matched') = (\"BankTransactionId\" IS NOT NULL))");
            t.HasCheckConstraint("CK_BankStatementLines_Values", "\"Type\" IN ('income','expense') AND \"Amount\" > 0");
        });
    }
}
