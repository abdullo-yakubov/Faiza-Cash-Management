namespace FaizaDistribution.Domain;

public class Organization
{
    public int Id { get; set; } = 1;
    public string Name { get; set; } = "ООО «Фаиза»";
    public string Currency { get; set; } = "TJS";
    public string TimeZone { get; set; } = "Asia/Dushanbe";
    public decimal? ApprovalThreshold { get; set; }
    public int IdleLockMinutes { get; set; } = 3;
    public int SessionAbsoluteHours { get; set; } = 12;
}
