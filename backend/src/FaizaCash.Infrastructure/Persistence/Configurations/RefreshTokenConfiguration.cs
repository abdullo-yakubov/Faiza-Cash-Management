using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations;

internal sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.HasOne<UserSession>().WithMany().HasForeignKey(x => x.SessionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => x.SessionId);
        builder.HasIndex(x => x.Hash).IsUnique();
        builder.HasOne<RefreshToken>().WithMany().HasForeignKey(x => x.ReplacedBy).OnDelete(DeleteBehavior.Restrict);
    }
}
