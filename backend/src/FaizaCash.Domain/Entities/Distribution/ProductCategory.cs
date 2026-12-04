namespace FaizaDistribution.Domain;

/// <summary>Товарная категория (не путать с категориями доходов и расходов кассы).</summary>
public class ProductCategory
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public long? ParentId { get; set; }
    public bool Active { get; set; } = true;
}
