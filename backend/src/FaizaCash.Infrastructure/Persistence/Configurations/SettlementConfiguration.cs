using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations;

internal sealed class SettlementConfiguration : IEntityTypeConfiguration<Settlement>
{
    public void Configure(EntityTypeBuilder<Settlement> builder)
    {
        builder.Property(x => x.TotalAmount).HasPrecision(18, 2);
        builder.Property(x => x.PaidAmount).HasPrecision(18, 2);
        builder.HasOne(x => x.Counterparty).WithMany().HasForeignKey(x => x.CounterpartyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.CounterpartyId, x.Status });
        builder.HasIndex(x => new { x.Status, x.DueDate });
        builder.HasIndex(x => new { x.CreatedBy, x.RequestKey }).IsUnique();
        builder.Property(x => x.SourceModule).HasMaxLength(40);
        builder.Property(x => x.SourceDocumentType).HasMaxLength(40);
        // V10: один документ-источник — одна задолженность (идемпотентность ISettlementService).
        builder.HasIndex(x => new { x.SourceModule, x.SourceDocumentType, x.SourceDocumentId }).IsUnique().HasFilter("\"SourceModule\" IS NOT NULL");
        builder.Property(x => x.RequestKey).HasDefaultValueSql("gen_random_uuid()");
        builder.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Responsible).WithMany().HasForeignKey(x => x.ResponsibleId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.CancelledBy).OnDelete(DeleteBehavior.Restrict);
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Settlements_Status", "\"Status\" IN ('open','partially_paid','paid','cancelled') AND (\"Status\" <> 'cancelled' OR (\"PaidAmount\" = 0 AND \"CancelledAt\" IS NOT NULL))");
            t.HasCheckConstraint("CK_Settlements_Direction", "\"Direction\" IN ('receivable','payable')");
            t.HasCheckConstraint("CK_Settlements_Basis", "\"BasisType\" IN ('order','delivery','return','manual') AND char_length(btrim(\"BasisReference\")) BETWEEN 1 AND 120");
            t.HasCheckConstraint("CK_Settlements_Amounts", "\"TotalAmount\" > 0 AND \"PaidAmount\" >= 0 AND \"PaidAmount\" <= \"TotalAmount\"");
        });
    }
}
