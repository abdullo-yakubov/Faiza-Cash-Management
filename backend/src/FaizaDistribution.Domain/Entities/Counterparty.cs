namespace FaizaDistribution.Domain;

public class Counterparty
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "other";
    public string? TaxCode { get; set; }
    public string? Contact { get; set; }
    public bool Active { get; set; } = true;
}
