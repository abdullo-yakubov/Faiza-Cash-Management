using FaizaDistribution.Application;
using System.Security.Claims;
namespace FaizaDistribution.Api;
public sealed class CurrentActor(IHttpContextAccessor accessor) : ICurrentActor
{
    public Guid? UserId=>Guid.TryParse(accessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier),out var id)?id:null;
    public AuditContext? Context=>accessor.HttpContext is { } c ? For(c) : null;

    public static AuditContext For(HttpContext c)
    {
        var roles=string.Join(',',c.User.FindAll(ClaimTypes.Role).Select(x=>x.Value).Order());
        var agent=c.Request.Headers.UserAgent.ToString();
        return new AuditContext(roles.Length==0?null:roles,c.Connection.RemoteIpAddress?.ToString(),agent.Length==0?null:agent[..Math.Min(agent.Length,300)],
            Guid.TryParse(c.User.FindFirstValue("sid"),out var sid)?sid:null,c.TraceIdentifier);
    }
}
