namespace FaizaDistribution.Domain;

public class Category
{
    public long Id { get; set; }
    public string Type { get; set; } = "";
    public long? ParentId { get; set; }
    public string Name { get; set; } = "";
    public bool Active { get; set; } = true;
}
