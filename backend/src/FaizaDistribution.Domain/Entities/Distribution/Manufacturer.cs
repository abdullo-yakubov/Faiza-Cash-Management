namespace FaizaDistribution.Domain;

/// <summary>Производитель продукции.</summary>
public class Manufacturer
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public long? CounterpartyId { get; set; }
    public Counterparty? Counterparty { get; set; }
    public string? Country { get; set; }
    public bool Active { get; set; } = true;
}
