using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations;

internal sealed class DocumentSequenceConfiguration : IEntityTypeConfiguration<DocumentSequence>
{
    public void Configure(EntityTypeBuilder<DocumentSequence> builder)
    {
        builder.HasKey(x => new { x.CashboxId, x.Type, x.Year });
        builder.HasOne<Cashbox>().WithMany().HasForeignKey(x => x.CashboxId).OnDelete(DeleteBehavior.Restrict);
        builder
            .ToTable(t => t.HasCheckConstraint("CK_Sequences_Values", "\"Type\" IN ('income','expense') AND \"Year\" BETWEEN 1 AND 9999 AND \"LastNumber\" >= 0"));
    }
}
