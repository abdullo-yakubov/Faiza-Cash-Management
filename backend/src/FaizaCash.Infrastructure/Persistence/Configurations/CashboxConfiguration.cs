using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations;

internal sealed class CashboxConfiguration : IEntityTypeConfiguration<Cashbox>
{
    public void Configure(EntityTypeBuilder<Cashbox> builder)
    {
        builder.HasIndex(x => x.Code).IsUnique();
        builder.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Currency).WithMany().HasForeignKey(x => x.CurrencyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.ResponsibleUserId).OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne(x => x.Opening)
            .WithOne(x => x.Cashbox)
            .HasForeignKey<CashboxOpening>(x => x.CashboxId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Property(x => x.BalanceLimit).HasPrecision(18, 2);
        builder
            .ToTable(t => t.HasCheckConstraint("CK_Cashboxes_BalanceLimit", "\"BalanceLimit\" IS NULL OR \"BalanceLimit\" >= 0"));
    }
}
