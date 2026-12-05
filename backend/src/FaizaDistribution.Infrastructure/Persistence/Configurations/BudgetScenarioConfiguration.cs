using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations;

internal sealed class BudgetScenarioConfiguration : IEntityTypeConfiguration<BudgetScenario>
{
    static readonly DateTime Seeded = new(2026, 12, 5, 0, 0, 0, DateTimeKind.Utc);

    public void Configure(EntityTypeBuilder<BudgetScenario> b)
    {
        b.ToTable("BudgetScenarios", t =>
        {
            t.HasCheckConstraint("CK_BudgetScenarios_Factors", "\"InflowFactor\" >= 0 AND \"InflowFactor\" <= 5 AND \"OutflowFactor\" >= 0 AND \"OutflowFactor\" <= 5");
            t.HasCheckConstraint("CK_BudgetScenarios_Code", "\"Code\" ~ '^[a-z0-9_-]{1,30}$'");
        });
        b.Property(x => x.Code).HasMaxLength(30);
        b.Property(x => x.Name).HasMaxLength(120);
        b.Property(x => x.Note).HasMaxLength(500);
        b.Property(x => x.InflowFactor).HasPrecision(6, 4);
        b.Property(x => x.OutflowFactor).HasPrecision(6, 4);
        b.HasIndex(x => x.Code).IsUnique();
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UpdatedBy).OnDelete(DeleteBehavior.Restrict);
        // Три базовых сценария ТЗ: базовый, оптимистичный, пессимистичный. Коэффициенты можно изменить в интерфейсе.
        b.HasData(
            new BudgetScenario { Id = 1, Code = "base", Name = "Базовый", InflowFactor = 1.0000m, OutflowFactor = 1.0000m, Note = "Плановые платежи и погашения долгов без изменений.", UpdatedAt = Seeded },
            new BudgetScenario { Id = 2, Code = "optimistic", Name = "Оптимистичный", InflowFactor = 1.1000m, OutflowFactor = 0.9500m, Note = "Поступления +10 %, расходы −5 %.", UpdatedAt = Seeded },
            new BudgetScenario { Id = 3, Code = "pessimistic", Name = "Пессимистичный", InflowFactor = 0.8500m, OutflowFactor = 1.1000m, Note = "Поступления −15 %, расходы +10 %.", UpdatedAt = Seeded });
    }
}
