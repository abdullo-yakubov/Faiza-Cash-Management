using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations.Distribution;

internal sealed class ProductPriceConfiguration : IEntityTypeConfiguration<ProductPrice>
{
    public void Configure(EntityTypeBuilder<ProductPrice> b)
    {
        b.ToTable("DistProductPrices",t=>t.HasCheckConstraint("CK_DistProductPrices_Price","\"Price\" > 0"));b.Property(x=>x.Price).HasPrecision(18,2);
        b.HasIndex(x=>new{x.PriceListId,x.ProductId,x.ValidFrom});b.HasOne(x=>x.PriceList).WithMany().HasForeignKey(x=>x.PriceListId).OnDelete(DeleteBehavior.Restrict);b.HasOne(x=>x.Product).WithMany().HasForeignKey(x=>x.ProductId).OnDelete(DeleteBehavior.Restrict);b.HasOne<User>().WithMany().HasForeignKey(x=>x.CreatedBy).OnDelete(DeleteBehavior.Restrict);
    }
}
