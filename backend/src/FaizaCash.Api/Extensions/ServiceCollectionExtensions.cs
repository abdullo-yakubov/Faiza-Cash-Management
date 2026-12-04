using System.Net;
using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using FaizaDistribution.Api.Middleware;
using FaizaDistribution.Api.Settings;
using FaizaDistribution.Application;
using FaizaDistribution.Infrastructure;
using FaizaDistribution.Infrastructure.Settings;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.IdentityModel.Tokens;

namespace FaizaDistribution.Api.Extensions;

public static class ServiceCollectionExtensions
{
    private const long MaxRequestBodyBytes = 6 * 1024 * 1024;
    private static readonly TimeSpan AppleTokenTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan TokenClockSkew = TimeSpan.FromSeconds(20);

    /// <summary>HTTP-specific services: settings, security, logging, CORS, rate limits, JWT authentication.</summary>
    public static WebApplicationBuilder AddApiServices(this WebApplicationBuilder builder)
    {
        var services = builder.Services;
        var configuration = builder.Configuration;

        builder.WebHost.ConfigureKestrel(kestrel => kestrel.Limits.MaxRequestBodySize = MaxRequestBodyBytes);
        if (builder.Environment.IsProduction()) AddProductionSafeguards(services, configuration);

        services.Configure<FrontendSettings>(configuration.GetSection(FrontendSettings.SectionName));
        services.Configure<AppleSettings>(configuration.GetSection(AppleSettings.SectionName));
        services.Configure<SeedSettings>(configuration.GetSection(SeedSettings.SectionName));
        services.Configure<RecoverySettings>(configuration.GetSection(RecoverySettings.SectionName));

        services.AddSingleton<RecoveryMail>();
        services.AddHostedService(provider => provider.GetRequiredService<RecoveryMail>());
        services.AddHttpClient("apple-token", client => client.Timeout = AppleTokenTimeout)
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        services.AddSingleton<AppleSignIn>();
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentActor, CurrentActor>();

        AddLogging(builder);
        services.ConfigureHttpJsonOptions(options => options.SerializerOptions.Converters.Add(new DecimalStringConverter()));
        services.AddMemoryCache();
        AddCors(services, configuration);
        AddRateLimits(services, configuration);
        AddJwtAuthentication(services, configuration);
        services.AddAuthorization();
        services.AddOpenApi();
        return builder;
    }

    /// <summary>Production refuses to start without a secure refresh cookie and an explicit list of trusted proxies.</summary>
    private static void AddProductionSafeguards(IServiceCollection services, IConfiguration configuration)
    {
        var cookie = configuration.GetSection(RefreshCookieSettings.SectionName).Get<RefreshCookieSettings>();
        if (cookie?.Secure != true)
            throw new InvalidOperationException("Production requires RefreshCookie:Secure=true.");

        var configuredProxies = configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [];
        if (configuredProxies.Length == 0)
            throw new InvalidOperationException("Production requires at least one trusted ForwardedHeaders:KnownProxies entry.");
        var trustedProxies = configuredProxies
            .Select(value => IPAddress.TryParse(value, out var address)
                ? address
                : throw new InvalidOperationException($"Invalid trusted proxy address: {value}"))
            .ToArray();

        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = 1;
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();
            foreach (var proxy in trustedProxies) options.KnownProxies.Add(proxy);
        });
    }

    /// <summary>Structured JSON logs to the console and to daily files (<c>Logs:Directory</c>).</summary>
    private static void AddLogging(WebApplicationBuilder builder)
    {
        builder.Logging.ClearProviders();
        builder.Logging.AddJsonConsole();
        builder.Logging.AddProvider(new JsonFileLoggerProvider(builder.Configuration["Logs:Directory"] ?? ".runtime/logs"));
    }

    private static void AddCors(IServiceCollection services, IConfiguration configuration)
    {
        var frontend = configuration.GetSection(FrontendSettings.SectionName).Get<FrontendSettings>() ?? new FrontendSettings();
        var origins = frontend.AllowedOrigins();
        services.AddCors(options => options.AddDefaultPolicy(policy =>
            policy.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));
    }

    private static void AddRateLimits(IServiceCollection services, IConfiguration configuration)
    {
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            foreach (var (policy, defaultPermits) in RateLimitPolicies.DefaultPermitsPerMinute)
            {
                var permits = configuration.GetValue("RateLimits:" + policy, defaultPermits);
                options.AddPolicy(policy, context => RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
            }
        });
    }

    private static void AddJwtAuthentication(IServiceCollection services, IConfiguration configuration)
    {
        var jwt = configuration.GetSection(JwtSettings.SectionName).Get<JwtSettings>() ?? new JwtSettings();
        var key = jwt.Key ?? throw new InvalidOperationException("Jwt:Key is not configured.");
        if (key.Length < JwtSettings.MinimumKeyLength)
            throw new InvalidOperationException("Jwt:Key must have at least 32 characters.");

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = jwt.Issuer,
                ValidateAudience = true,
                ValidAudience = jwt.Audience,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),
                ValidateLifetime = true,
                ClockSkew = TokenClockSkew,
                NameClaimType = ClaimTypes.NameIdentifier,
                RoleClaimType = ClaimTypes.Role,
            });
    }
}
