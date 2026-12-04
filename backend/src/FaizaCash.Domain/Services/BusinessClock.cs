namespace FaizaDistribution.Domain;

/// <summary>Учётная дата организации: все кассовые даты считаются по времени Душанбе.</summary>
public static class BusinessClock
{
    public const string TimeZoneId = "Asia/Dushanbe";
    public static DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow, TimeZoneId));
}
