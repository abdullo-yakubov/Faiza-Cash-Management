using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations;

internal sealed class CashAccessConfiguration : IEntityTypeConfiguration<CashAccess>
{
    public void Configure(EntityTypeBuilder<CashAccess> builder)
    {
        builder.HasKey(x => new { x.UserId, x.CashboxId });
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Cashbox>().WithMany().HasForeignKey(x => x.CashboxId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => x.CashboxId);
    }
}
