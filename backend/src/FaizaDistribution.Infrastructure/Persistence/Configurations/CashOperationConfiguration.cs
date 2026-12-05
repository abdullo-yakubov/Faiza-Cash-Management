using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations;

internal sealed class CashOperationConfiguration : IEntityTypeConfiguration<CashOperation>
{
    public void Configure(EntityTypeBuilder<CashOperation> builder)
    {
        builder.HasOne(x => x.Author).WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Cashbox>().WithMany().HasForeignKey(x => x.CashboxId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Category).WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Counterparty).WithMany().HasForeignKey(x => x.CounterpartyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<DocumentType>().WithMany().HasForeignKey(x => x.DocumentTypeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CashShift>().WithMany().HasForeignKey(x => x.ShiftId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.PostedBy).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CashOperation>().WithMany().HasForeignKey(x => x.ReversalOfId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CashOperation>().WithMany().HasForeignKey(x => x.ReversalId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Transfer).WithMany().HasForeignKey(x => x.TransferId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(x => x.Version).IsConcurrencyToken();
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.HasIndex(x => new { x.CreatedBy, x.RequestKey }).IsUnique();
        // Покрывающий частичный индекс для расчёта остатков и аналитики (замер Agent 03: 95 → 30 мс на 100 тыс. документов).
        builder.HasIndex(x => new { x.CashboxId, x.Date }).IncludeProperties(x => new { x.Type, x.Amount, x.CategoryId }).HasFilter("\"Status\" = 'posted'").HasDatabaseName("IX_Operations_Posted_CashboxId_Date");
        builder.HasIndex(x => x.ReversalOfId).IsUnique().HasFilter("\"ReversalOfId\" IS NOT NULL");
        builder.HasIndex(x => x.ReversalId).IsUnique().HasFilter("\"ReversalId\" IS NOT NULL");
        builder.HasIndex(x => new { x.CashboxId, x.Date, x.PostingSeq });
        builder.HasIndex(x => x.TransferId);
        builder.HasIndex(x => new { x.CashboxId, x.DocumentNumber }).IsUnique().HasFilter("\"DocumentNumber\" IS NOT NULL");
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Amount", "\"Amount\" > 0 AND \"Amount\" <= 9999999999999999.99");
            t.HasCheckConstraint("CK_Operations_RequiredApprovals", "\"RequiredApprovals\" BETWEEN 0 AND 3");
            t.HasCheckConstraint("CK_Type", "\"Type\" IN ('income','expense')");
            t.HasCheckConstraint("CK_Operations_Status", "\"Status\" IN ('draft','pending_approval','approved','rejected','posted')");
            t.HasCheckConstraint("CK_Operations_Approval", "\"Status\" NOT IN ('approved') OR (\"ApprovedBy\" IS NOT NULL AND \"ApprovedBy\" <> \"CreatedBy\")");
            t.HasCheckConstraint("CK_Operations_PostingMetadata", "(\"Status\"<>'posted' AND \"DocumentNumber\" IS NULL AND \"PostingSeq\" IS NULL AND \"PostedAt\" IS NULL AND \"PostedBy\" IS NULL) OR (\"Status\"='posted' AND \"DocumentNumber\" IS NOT NULL AND \"PostingSeq\" IS NOT NULL AND \"PostedAt\" IS NOT NULL AND \"PostedBy\" IS NOT NULL)");
            t.HasCheckConstraint("CK_Operations_Reversal", "\"IsReversal\" = (\"ReversalOfId\" IS NOT NULL) AND (NOT \"IsReversal\" OR nullif(btrim(\"ReversalReason\"),'') IS NOT NULL)");
        });
    }
}
