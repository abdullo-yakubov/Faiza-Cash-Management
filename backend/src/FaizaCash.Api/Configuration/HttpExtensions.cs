using System.Security.Claims;
namespace FaizaDistribution.Api;
public static class Local { public static DateOnly Today => FaizaDistribution.Domain.BusinessClock.Today; }
public static class HttpExt
{
    public static Guid UserId(this HttpContext c) => Guid.Parse(c.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    public static Guid? SessionId(this HttpContext c) => Guid.TryParse(c.User.FindFirstValue("sid"), out var id) ? id : null;
}
