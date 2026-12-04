namespace FaizaDistribution.Domain;

/// <summary>
/// Расширение контрагента для дистрибуции (D-004): роли партнёра и коммерческие условия.
/// Второго справочника контрагентов нет: ключ профиля — Id контрагента.
/// </summary>
public class PartnerProfile
{
    public long CounterpartyId { get; set; }
    public Counterparty Counterparty { get; set; } = null!;
    public bool IsCustomer { get; set; }
    public bool IsSupplier { get; set; }
    public bool IsManufacturer { get; set; }
    public int PaymentTermsDays { get; set; }
    public decimal? CreditLimit { get; set; }
    public string Status { get; set; } = "active";
    public string? Note { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
