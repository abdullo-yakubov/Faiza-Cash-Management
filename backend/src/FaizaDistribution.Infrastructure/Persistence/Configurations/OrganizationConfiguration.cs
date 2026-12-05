using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations;

internal sealed class OrganizationConfiguration : IEntityTypeConfiguration<Organization>
{
    public void Configure(EntityTypeBuilder<Organization> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.ApprovalThreshold).HasPrecision(18, 2);
        builder
            .ToTable(t => t.HasCheckConstraint("CK_Organizations_Session", "\"IdleLockMinutes\" BETWEEN 1 AND 60 AND \"SessionAbsoluteHours\" BETWEEN 1 AND 24 AND (\"ApprovalThreshold\" IS NULL OR \"ApprovalThreshold\" > 0)"));
    }
}
