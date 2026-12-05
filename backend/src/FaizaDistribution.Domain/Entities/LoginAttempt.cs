namespace FaizaDistribution.Domain;

public class LoginAttempt
{
    public long Id { get; set; }
    public string Login { get; set; } = "";
    public string Ip { get; set; } = "";
    public bool Succeeded { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
