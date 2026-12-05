namespace FaizaDistribution.Domain;

/// <summary>Прайс-лист закупочных или отпускных цен.</summary>
public class PriceList
{
    public long Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "sale";
    public bool Active { get; set; } = true;
}
