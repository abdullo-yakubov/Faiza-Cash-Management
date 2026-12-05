using Microsoft.Extensions.Options;
using FaizaDistribution.Api.Settings;
using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using FaizaDistribution.Infrastructure;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace FaizaDistribution.Api;

public sealed class AppleSignIn(IOptions<AppleSettings> options, IDataProtectionProvider protection, IHttpClientFactory clients)
{
    private const string Issuer = "https://appleid.apple.com";
    private const string Callback = "/api/apple/callback";
    private const string Cookie = "__Host-faiza-apple";
    private readonly ITimeLimitedDataProtector _tickets = protection.CreateProtector("faiza.apple.browser.v1").ToTimeLimitedDataProtector();
    private readonly ConfigurationManager<OpenIdConnectConfiguration> _metadata = new(
        Issuer + "/.well-known/openid-configuration", new OpenIdConnectConfigurationRetriever());

    private string? ClientId => options.Value.ClientId;
    private string? Secret => options.Value.ClientSecret;
    private string? RedirectUri => options.Value.RedirectUri;
    public bool Enabled => !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(Secret)
        && Uri.TryCreate(RedirectUri, UriKind.Absolute, out var uri) && uri.Scheme == "https"
        && uri.AbsolutePath == Callback && uri.Query.Length == 0 && uri.Fragment.Length == 0 && uri.UserInfo.Length == 0;

    private static CookieOptions CookieSettings() => new() {
        Secure = true, HttpOnly = true, SameSite = SameSiteMode.None, Path = "/", MaxAge = TimeSpan.FromMinutes(10)
    };

    public IResult Start(HttpContext ctx)
    {
        ctx.Response.Headers.CacheControl = "no-store";
        if (!Enabled) return Results.Redirect("/#apple-error");
        var state = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var nonce = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        ctx.Response.Cookies.Append(Cookie, _tickets.Protect(state + "." + nonce, TimeSpan.FromMinutes(10)), CookieSettings());
        return Results.Redirect(QueryHelpers.AddQueryString(Issuer + "/auth/authorize", new Dictionary<string, string?>
        {
            ["client_id"] = ClientId, ["redirect_uri"] = RedirectUri, ["response_type"] = "code",
            ["response_mode"] = "form_post", ["state"] = state, ["nonce"] = nonce
        }));
    }

    public async Task<IResult> Complete(HttpContext ctx, CashDb db, Audit audit, TokenIssuer tokens)
    {
        ctx.Response.Headers.CacheControl = "no-store";
        var failed = Results.Redirect("/#apple-error");
        if (!Enabled || !ctx.Request.HasFormContentType || !ctx.Request.Cookies.TryGetValue(Cookie, out var ticket)) return failed;
        var ct = ctx.RequestAborted;
        try
        {
            var form = await ctx.Request.ReadFormAsync(ct);
            var correlation = _tickets.Unprotect(ticket).Split('.');
            if (correlation.Length != 2 || form["state"] != correlation[0]) return failed;
            ctx.Response.Cookies.Delete(Cookie, CookieSettings());
            var code = form["code"].ToString();
            if (string.IsNullOrWhiteSpace(code) || code.Length > 4096) return failed;
            using var client = clients.CreateClient("apple-token");
            using var data = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = ClientId!, ["client_secret"] = Secret!, ["redirect_uri"] = RedirectUri!,
                ["grant_type"] = "authorization_code", ["code"] = code
            });
            using var response = await client.PostAsync(Issuer + "/auth/token", data, ct);
            if (!response.IsSuccessStatusCode) return failed;
            var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: ct);
            if (!body.TryGetProperty("id_token", out var idToken) || idToken.ValueKind != JsonValueKind.String) return failed;
            var metadata = await _metadata.GetConfigurationAsync(ct);
            var identity = new JwtSecurityTokenHandler { MapInboundClaims = false }.ValidateToken(idToken.GetString(), new TokenValidationParameters
            {
                ValidateIssuer = true, ValidIssuer = Issuer, ValidateAudience = true, ValidAudience = ClientId,
                ValidateLifetime = true, ClockSkew = TimeSpan.FromSeconds(30), ValidateIssuerSigningKey = true,
                IssuerSigningKeys = metadata.SigningKeys, ValidAlgorithms = [SecurityAlgorithms.RsaSha256]
            }, out _);
            if (identity.FindFirst("nonce")?.Value != correlation[1]) return failed;
            var subject = identity.FindFirst("sub")?.Value;
            if (subject is null || !options.Value.Accounts.TryGetValue(subject, out var account) || !Guid.TryParse(account, out var userId)) return failed;
            var user = await db.Users.Include(x => x.UserRoles).ThenInclude(x => x.Role)
                .SingleOrDefaultAsync(x => x.Id == userId && x.Active, ct);
            // Apple ID не заменяет второй фактор, включённый в самой системе.
            if (user is null || user.TotpEnabled) return failed;
            await audit.Add(user.Id, "login", "user", null, new { provider = "apple" });
            await tokens.IssueAsync(user, ctx);
            return Results.Redirect("/");
        }
        catch (SecurityTokenSignatureKeyNotFoundException) { _metadata.RequestRefresh(); return failed; }
        catch (Exception ex) when (ex is CryptographicException or SecurityTokenException or HttpRequestException
            or JsonException or ArgumentException or InvalidDataException or InvalidOperationException
            || ex is OperationCanceledException && !ct.IsCancellationRequested) { return failed; }
    }
}

public static class AppleEndpoints
{
    public static void MapAppleSignIn(this WebApplication app)
    {
        app.MapGet("/api/auth/apple/status", (AppleSignIn apple) => Results.Ok(new { enabled = apple.Enabled }));
        app.MapGet("/api/auth/apple/start", (HttpContext ctx, AppleSignIn apple) => apple.Start(ctx)).RequireRateLimiting(RateLimitPolicies.Login);
        app.MapPost("/api/apple/callback", (HttpContext ctx, CashDb db, Audit audit, TokenIssuer tokens, AppleSignIn apple) =>
            apple.Complete(ctx, db, audit, tokens)).RequireRateLimiting(RateLimitPolicies.Login);
    }
}
