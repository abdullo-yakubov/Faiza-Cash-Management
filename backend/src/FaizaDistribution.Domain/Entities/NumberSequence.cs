namespace FaizaDistribution.Domain;

/// <summary>Атомарные счётчики номеров: сотрудники, смены, переводы, коды касс.</summary>
public class NumberSequence
{
    public string Scope { get; set; } = "";
    public int Year { get; set; }
    public long LastNumber { get; set; }
}
