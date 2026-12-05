using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations;

internal sealed class BankTransactionConfiguration : IEntityTypeConfiguration<BankTransaction>
{
    public void Configure(EntityTypeBuilder<BankTransaction> builder)
    {
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.Description).HasMaxLength(500);
        builder.Property(x => x.Reference).HasMaxLength(120);
        builder.Property(x => x.Number).HasMaxLength(40);
        builder.Property(x => x.ReversalReason).HasMaxLength(500);
        builder.HasOne<BankAccount>().WithMany().HasForeignKey(x => x.BankAccountId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Counterparty>().WithMany().HasForeignKey(x => x.CounterpartyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Category>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<BankTransaction>().WithMany().HasForeignKey(x => x.ReversalOfId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<BankTransaction>().WithMany().HasForeignKey(x => x.ReversalId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.CreatedBy, x.RequestKey }).IsUnique();
        builder.HasIndex(x => x.Number).IsUnique();
        builder.HasIndex(x => new { x.BankAccountId, x.PostingSeq }).IsUnique();
        builder.HasIndex(x => new { x.BankAccountId, x.Date });
        builder.HasIndex(x => x.ReversalOfId).IsUnique().HasFilter("\"ReversalOfId\" IS NOT NULL");
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_BankTransactions_Amount", "\"Amount\" > 0 AND \"Amount\" <= 9999999999999999.99");
            t.HasCheckConstraint("CK_BankTransactions_Type", "\"Type\" IN ('income','expense')");
            t.HasCheckConstraint("CK_BankTransactions_Kind", "\"Kind\" IN ('receipt','payment','fee','transfer_in','transfer_out','cash_deposit','cash_withdrawal','collection_in','reversal')");
            t.HasCheckConstraint("CK_BankTransactions_KindType", "(\"Kind\" IN ('receipt','transfer_in','cash_deposit','collection_in') AND \"Type\"='income') OR (\"Kind\" IN ('payment','fee','transfer_out','cash_withdrawal') AND \"Type\"='expense') OR \"Kind\"='reversal'");
            t.HasCheckConstraint("CK_BankTransactions_Reversal", "(\"Kind\"='reversal') = (\"ReversalOfId\" IS NOT NULL) AND (\"ReversalOfId\" IS NULL OR nullif(btrim(\"ReversalReason\"),'') IS NOT NULL)");
        });
    }
}
