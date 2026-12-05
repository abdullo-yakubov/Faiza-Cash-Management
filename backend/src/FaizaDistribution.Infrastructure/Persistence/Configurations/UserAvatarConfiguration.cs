using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations;

internal sealed class UserAvatarConfiguration : IEntityTypeConfiguration<UserAvatar>
{
    public void Configure(EntityTypeBuilder<UserAvatar> builder)
    {
        builder.HasKey(x => x.UserId);
        builder.Property(x => x.ContentType).HasMaxLength(20);
        builder.Property(x => x.Sha256).HasMaxLength(64);
        builder.HasOne<User>().WithOne().HasForeignKey<UserAvatar>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_UserAvatars_ContentType", "\"ContentType\" IN ('image/png','image/webp')");
            t.HasCheckConstraint("CK_UserAvatars_Size", "octet_length(\"Data\") BETWEEN 1 AND 307200");
        });
    }
}
