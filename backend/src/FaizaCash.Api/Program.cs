using FaizaCash.Application;
using FaizaCash.Infrastructure;
using FaizaCash.Api;
using FaizaCash.Api.Middleware;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.Net;
using FaizaCash.Infrastructure.Services;
using FaizaCash.Infrastructure.Settings;
using FaizaCash.Api.Settings;
using Microsoft.Extensions.Options;


var builder = WebApplication.CreateBuilder(args);
builder.Services.Configure<JwtSettings>(builder.Configuration.GetSection(JwtSettings.SectionName));
builder.Services.Configure<RefreshCookieSettings>(builder.Configuration.GetSection(RefreshCookieSettings.SectionName));
builder.Services.Configure<SecuritySettings>(builder.Configuration.GetSection(SecuritySettings.SectionName));
builder.Services.Configure<BackupSettings>(builder.Configuration.GetSection(BackupSettings.SectionName));
builder.Services.Configure<FrontendSettings>(builder.Configuration.GetSection(FrontendSettings.SectionName));
builder.Services.Configure<AppleSettings>(builder.Configuration.GetSection(AppleSettings.SectionName));
builder.Services.Configure<SeedSettings>(builder.Configuration.GetSection(SeedSettings.SectionName));
builder.Services.Configure<RecoverySettings>(builder.Configuration.GetSection(RecoverySettings.SectionName));
builder.WebHost.ConfigureKestrel(x => x.Limits.MaxRequestBodySize = 6 * 1024 * 1024);
if (builder.Environment.IsProduction())
{
    if(builder.Configuration.GetSection(RefreshCookieSettings.SectionName).Get<RefreshCookieSettings>()?.Secure!=true)throw new InvalidOperationException("Production requires RefreshCookie:Secure=true.");
    var configuredProxies=builder.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>()??[];
    if(configuredProxies.Length==0)throw new InvalidOperationException("Production requires at least one trusted ForwardedHeaders:KnownProxies entry.");
    var trustedProxies=configuredProxies.Select(value=>IPAddress.TryParse(value,out var address)?address:throw new InvalidOperationException($"Invalid trusted proxy address: {value}")).ToArray();
    builder.Services.Configure<ForwardedHeadersOptions>(options=>
    {
        options.ForwardedHeaders=ForwardedHeaders.XForwardedFor|ForwardedHeaders.XForwardedProto;
        options.ForwardLimit=1;
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
        foreach(var proxy in trustedProxies)options.KnownProxies.Add(proxy);
    });
}
var cs = builder.Configuration.GetConnectionString("CashDb") ?? throw new InvalidOperationException("CashDb is not configured.");
var jwt = builder.Configuration.GetSection(JwtSettings.SectionName).Get<JwtSettings>() ?? new JwtSettings();
var jwtKey = jwt.Key ?? throw new InvalidOperationException("Jwt:Key is not configured.");
if (jwtKey.Length < JwtSettings.MinimumKeyLength) throw new InvalidOperationException("Jwt:Key must have at least 32 characters.");
var jwtIssuer = jwt.Issuer;
var jwtAudience = jwt.Audience;
builder.Services.AddDbContext<CashDb>(x => x.UseNpgsql(cs));
builder.Services.AddScoped<Audit>();
builder.Services.AddScoped<TokenIssuer>();
// Ключи подписывают ссылки восстановления и шифруют секреты двухфакторного входа, поэтому в контейнере нужен постоянный каталог.
var protection = builder.Services.AddDataProtection().SetApplicationName("FaizaCash");
if (builder.Configuration["DataProtection:KeysDirectory"] is { Length: > 0 } keysDirectory)
    protection.PersistKeysToFileSystem(Directory.CreateDirectory(keysDirectory));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<TwoFactor>();
builder.Services.AddSingleton<RecoveryLinks>();
builder.Services.AddSingleton<RecoveryMail>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<RecoveryMail>());
builder.Services.AddHttpClient("apple-token", client => client.Timeout = TimeSpan.FromSeconds(15)).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddSingleton<AppleSignIn>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentActor,CurrentActor>();
builder.Services.AddScoped<ICashboxAccess,CashboxAccessService>();
builder.Services.AddSingleton<BackupService>();
builder.Services.AddHostedService<BackupScheduler>();
// Хеш-цепочка журнала аудита запечатывается в фоне (V8.1).
builder.Services.AddHostedService<AuditSealService>();
builder.Services.AddScoped<IBalanceService,BalanceService>();
builder.Services.AddScoped<ILedgerService,LedgerService>();
builder.Services.AddScoped<ITransferService,TransferService>();
builder.Services.AddSingleton<IPdfReport,PdfReport>();
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole();
builder.Logging.AddProvider(new JsonFileLoggerProvider(builder.Configuration["Logs:Directory"] ?? ".runtime/logs"));
builder.Services.ConfigureHttpJsonOptions(o=>o.SerializerOptions.Converters.Add(new DecimalStringConverter()));
builder.Services.AddMemoryCache();
var frontendOrigins = (builder.Configuration.GetSection(FrontendSettings.SectionName).Get<FrontendSettings>() ?? new FrontendSettings()).AllowedOrigins();
builder.Services.AddCors(o=>o.AddDefaultPolicy(p=>p.WithOrigins(frontendOrigins).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = 429;
    // Значения по умолчанию можно переопределить RateLimits:<policy> (например, для тестового стенда).
    void PerAddress(string policy, int fallback) { var permits = builder.Configuration.GetValue("RateLimits:" + policy, fallback); options.AddPolicy(policy, c => System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
        c.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions { PermitLimit = permits, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 })); }
    PerAddress("login", 15);
    PerAddress("password", 10);
    PerAddress("session", 120);
    PerAddress("backup", 10);
    PerAddress("search", 60);
});
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(x => x.TokenValidationParameters = new()
{
    ValidateIssuer = true, ValidIssuer = jwtIssuer,
    ValidateAudience = true, ValidAudience = jwtAudience,
    ValidateIssuerSigningKey = true, IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
    ValidateLifetime = true, ClockSkew = TimeSpan.FromSeconds(20),
    NameClaimType = ClaimTypes.NameIdentifier, RoleClaimType = ClaimTypes.Role
});
builder.Services.AddAuthorization();
builder.Services.AddOpenApi();
var app = builder.Build();
app.UseForwardedHeaders();
if(app.Environment.IsProduction()||app.Environment.IsStaging()) { app.UseHttpsRedirection(); app.UseHsts(); }
app.UseExceptionHandler(e => e.Run(async c =>
{
    app.Logger.LogError(c.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>()?.Error, "Unhandled exception");
    await Results.Problem("Внутренняя ошибка сервера.", statusCode: 500).ExecuteAsync(c);
}));
app.Use(async (c, next) =>
{
    c.Response.Headers["X-Content-Type-Options"] = "nosniff";
    c.Response.Headers["X-Frame-Options"] = "DENY";
    c.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    c.Response.Headers["Content-Security-Policy"] = "default-src 'self'; style-src 'self'; script-src 'self'; base-uri 'self'; frame-ancestors 'none'";
    await next();
});
// Язык PDF, CSV и журнала. Принимается только известное значение.
app.Use((context, next) => { if (context.Request.Headers["X-Faiza-Language"] == "tg") System.Globalization.CultureInfo.CurrentUICulture = FaizaCash.Application.Texts.Tajik; return next(context); });
app.UseCors(); app.UseMiddleware<RequestMiddleware>(); app.UseRateLimiter(); app.UseAuthentication(); app.UseAuthorization(); app.UseMiddleware<AccessMiddleware>(); app.UseMiddleware<DirectoryCacheMiddleware>();
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<CashDb>();
    if(app.Environment.IsDevelopment()||app.Environment.IsEnvironment("Test"))await db.Database.MigrateAsync();
    else if((await db.Database.GetPendingMigrationsAsync()).Any())
        throw new InvalidOperationException("Database migrations are pending. Apply them using the deployment migration job before starting the API.");
    await ApiEndpoints.Seed(db, scope.ServiceProvider.GetRequiredService<IOptions<SeedSettings>>().Value, scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Seed"));
}

// Описание API доступно только в разработке и тестах.
if (app.Environment.IsDevelopment() || app.Environment.IsEnvironment("Test")) app.MapOpenApi();
app.MapRecovery();
app.MapAppleSignIn();
app.MapCashApi(builder.Configuration);
app.Run();
