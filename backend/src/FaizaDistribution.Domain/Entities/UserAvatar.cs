namespace FaizaDistribution.Domain;

/// <summary>Фото профиля сотрудника. Хранится отдельно от <see cref="User"/>, чтобы двоичные данные не читались вместе с учётной записью.</summary>
public class UserAvatar
{
    public Guid UserId { get; set; }
    public string ContentType { get; set; } = "";
    public byte[] Data { get; set; } = [];
    public string Sha256 { get; set; } = "";
    public int Width { get; set; }
    public int Height { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
