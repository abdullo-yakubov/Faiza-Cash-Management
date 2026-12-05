using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations.Distribution;

internal sealed class PartnerInteractionConfiguration : IEntityTypeConfiguration<PartnerInteraction>
{
    public void Configure(EntityTypeBuilder<PartnerInteraction> b)
    {
        b.ToTable("DistPartnerInteractions", t =>
        {
            t.HasCheckConstraint("CK_DistPartnerInteractions_Channel", "\"Channel\" IN ('call','visit','meeting','email','message')");
            t.HasCheckConstraint("CK_DistPartnerInteractions_Next", "(\"NextActionDate\" IS NULL) = (\"NextAction\" IS NULL) AND (\"NextActionDate\" IS NULL OR \"NextActionDate\" >= \"Date\")");
        });
        b.Property(x => x.Channel).HasMaxLength(12); b.Property(x => x.Subject).HasMaxLength(200);
        b.Property(x => x.Result).HasMaxLength(1000); b.Property(x => x.NextAction).HasMaxLength(300);
        b.HasIndex(x => new { x.CreatedBy, x.RequestKey }).IsUnique();
        b.HasIndex(x => new { x.CounterpartyId, x.Date });
        b.HasIndex(x => x.NextActionDate).HasFilter("\"NextActionDate\" IS NOT NULL AND \"NextActionDoneAt\" IS NULL");
        b.HasOne(x => x.Counterparty).WithMany().HasForeignKey(x => x.CounterpartyId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.Restrict);
    }
}
