using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations.Distribution;

// Маркетинг V10 (Agent 02): бюджет кампании — план, расходы — факт со ссылкой ровно на один финансовый документ.

internal sealed class MarketingCampaignConfiguration : IEntityTypeConfiguration<MarketingCampaign>
{
    public void Configure(EntityTypeBuilder<MarketingCampaign> b)
    {
        b.ToTable("DistMarketingCampaigns", t =>
        {
            t.HasCheckConstraint("CK_DistMarketingCampaigns_Kind", "\"Kind\" IN ('promotion','tasting','merchandising','brand_promotion','advertising')");
            t.HasCheckConstraint("CK_DistMarketingCampaigns_Status", "\"Status\" IN ('planned','active','completed','cancelled')");
            t.HasCheckConstraint("CK_DistMarketingCampaigns_Period", "\"EndDate\" >= \"StartDate\" AND \"Budget\" >= 0");
        });
        b.Property(x => x.Number).HasMaxLength(40); b.Property(x => x.Name).HasMaxLength(200); b.Property(x => x.Kind).HasMaxLength(20); b.Property(x => x.Status).HasMaxLength(12);
        b.Property(x => x.ContractReference).HasMaxLength(120); b.Property(x => x.Note).HasMaxLength(500); b.Property(x => x.Budget).HasPrecision(18, 2);
        b.HasIndex(x => x.Number).IsUnique(); b.HasIndex(x => new { x.CreatedBy, x.RequestKey }).IsUnique(); b.HasIndex(x => new { x.Status, x.StartDate });
        b.HasOne(x => x.Brand).WithMany().HasForeignKey(x => x.BrandId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Counterparty>().WithMany().HasForeignKey(x => x.CounterpartyId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Expenses).WithOne(x => x.Campaign).HasForeignKey(x => x.CampaignId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MarketingExpenseConfiguration : IEntityTypeConfiguration<MarketingExpense>
{
    public void Configure(EntityTypeBuilder<MarketingExpense> b)
    {
        b.ToTable("DistMarketingExpenses", t =>
        {
            t.HasCheckConstraint("CK_DistMarketingExpenses_Amount", "\"Amount\" > 0");
            t.HasCheckConstraint("CK_DistMarketingExpenses_Source", "(\"OperationId\" IS NOT NULL)::int + (\"BankTransactionId\" IS NOT NULL)::int + (\"SettlementId\" IS NOT NULL)::int = 1");
        });
        b.Property(x => x.Description).HasMaxLength(500); b.Property(x => x.Amount).HasPrecision(18, 2);
        b.HasIndex(x => new { x.CreatedBy, x.RequestKey }).IsUnique(); b.HasIndex(x => x.CampaignId);
        b.HasIndex(x => x.OperationId).IsUnique(); b.HasIndex(x => x.BankTransactionId).IsUnique(); b.HasIndex(x => x.SettlementId).IsUnique();
        b.HasOne<CashOperation>().WithMany().HasForeignKey(x => x.OperationId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<BankTransaction>().WithMany().HasForeignKey(x => x.BankTransactionId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Settlement>().WithMany().HasForeignKey(x => x.SettlementId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.Restrict);
    }
}
