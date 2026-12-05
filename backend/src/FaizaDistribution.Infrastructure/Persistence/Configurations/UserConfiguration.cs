using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.HasIndex(x => x.Login).IsUnique();
        builder.HasIndex(x => x.Email).IsUnique().HasFilter("\"Email\" IS NOT NULL");
        builder.HasIndex(x => x.EmployeeCode).IsUnique().HasFilter("\"EmployeeCode\" IS NOT NULL");
        builder.Property(x => x.Position).HasMaxLength(120);
        builder.Property(x => x.Phone).HasMaxLength(32);
        builder.Property(x => x.RecoveryCodes).HasDefaultValueSql("'{}'::text[]");
    }
}
