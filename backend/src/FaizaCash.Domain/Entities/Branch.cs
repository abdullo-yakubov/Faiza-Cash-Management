namespace FaizaDistribution.Domain;

public class Branch
{
    public long Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string City { get; set; } = "";
    public bool Active { get; set; } = true;
}
