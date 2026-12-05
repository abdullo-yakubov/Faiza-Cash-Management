using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations.Distribution;

internal sealed class TradeEquipmentConfiguration : IEntityTypeConfiguration<TradeEquipment>
{
    public void Configure(EntityTypeBuilder<TradeEquipment> b)
    {
        b.ToTable("DistTradeEquipment", t =>
        {
            t.HasCheckConstraint("CK_DistTradeEquipment_Kind", "\"Kind\" IN ('fridge','showcase','rack','display','other')");
            t.HasCheckConstraint("CK_DistTradeEquipment_Status", "\"Status\" IN ('in_stock','installed','repair','written_off')");
            // Установленное оборудование всегда у клиента и с датой установки; на складе и в ремонте — без клиента.
            t.HasCheckConstraint("CK_DistTradeEquipment_Placement", "(\"Status\" = 'installed' AND \"CustomerId\" IS NOT NULL AND \"InstalledOn\" IS NOT NULL) OR (\"Status\" <> 'installed' AND \"CustomerId\" IS NULL)");
        });
        b.Property(x => x.Code).HasMaxLength(30); b.Property(x => x.Kind).HasMaxLength(12); b.Property(x => x.Model).HasMaxLength(120);
        b.Property(x => x.SerialNumber).HasMaxLength(60); b.Property(x => x.Status).HasMaxLength(12); b.Property(x => x.Note).HasMaxLength(500);
        b.Property(x => x.Version).IsConcurrencyToken();
        b.HasIndex(x => x.Code).IsUnique(); b.HasIndex(x => new { x.BranchId, x.Status }); b.HasIndex(x => x.CustomerId);
        b.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Counterparty>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
    }
}
