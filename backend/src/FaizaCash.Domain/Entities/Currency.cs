namespace FaizaDistribution.Domain;

public class Currency
{
    public short Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public byte MinorUnits { get; set; } = 2;
}
