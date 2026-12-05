using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations.Distribution;

internal sealed class PartnerProfileConfiguration : IEntityTypeConfiguration<PartnerProfile>
{
    public void Configure(EntityTypeBuilder<PartnerProfile> b)
    {
        b.ToTable("DistPartnerProfiles",t=>{t.HasCheckConstraint("CK_DistPartnerProfiles_Status","\"Status\" IN ('active','suspended','closed')");t.HasCheckConstraint("CK_DistPartnerProfiles_Segment","\"Segment\" IS NULL OR \"Segment\" IN ('A','B','C')");t.HasCheckConstraint("CK_DistPartnerProfiles_Channel","\"Channel\" IS NULL OR \"Channel\" IN ('traditional','modern','horeca','wholesale')");t.HasCheckConstraint("CK_DistPartnerProfiles_Terms","\"PaymentTermsDays\" BETWEEN 0 AND 365 AND (\"CreditLimit\" IS NULL OR \"CreditLimit\" >= 0)");});
        b.HasKey(x=>x.CounterpartyId);b.Property(x=>x.CounterpartyId).ValueGeneratedNever();b.HasOne(x=>x.Counterparty).WithOne().HasForeignKey<PartnerProfile>(x=>x.CounterpartyId).OnDelete(DeleteBehavior.Restrict);b.Property(x=>x.CreditLimit).HasPrecision(18,2);b.Property(x=>x.Note).HasMaxLength(500);b.Property(x=>x.Status).HasMaxLength(12);b.Property(x=>x.Segment).HasMaxLength(1);b.Property(x=>x.Channel).HasMaxLength(12);b.Property(x=>x.Region).HasMaxLength(80);b.Property(x=>x.Address).HasMaxLength(200);b.HasIndex(x=>new{x.Segment,x.Channel});
    }
}
