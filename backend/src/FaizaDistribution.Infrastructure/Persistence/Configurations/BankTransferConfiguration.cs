using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations;

internal sealed class BankTransferConfiguration : IEntityTypeConfiguration<BankTransfer>
{
    public void Configure(EntityTypeBuilder<BankTransfer> builder)
    {
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.TargetAmount).HasPrecision(18, 2);
        builder.Property(x => x.Rate).HasPrecision(18, 6);
        builder.Property(x => x.Number).HasMaxLength(40);
        builder.Property(x => x.Description).HasMaxLength(500);
        builder.HasOne<BankAccount>().WithMany().HasForeignKey(x => x.SourceAccountId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<BankAccount>().WithMany().HasForeignKey(x => x.TargetAccountId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<BankTransaction>().WithMany().HasForeignKey(x => x.SourceTransactionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<BankTransaction>().WithMany().HasForeignKey(x => x.TargetTransactionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.CreatedBy, x.RequestKey }).IsUnique();
        builder.HasIndex(x => x.Number).IsUnique();
        builder.ToTable(t => t.HasCheckConstraint("CK_BankTransfers_Values", "\"SourceAccountId\" <> \"TargetAccountId\" AND \"Amount\" > 0 AND \"TargetAmount\" > 0 AND (\"Rate\" IS NULL OR \"Rate\" > 0)"));
    }
}
