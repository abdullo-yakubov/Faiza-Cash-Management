using FaizaDistribution.Application;
using FaizaDistribution.Infrastructure.Services;
using FaizaDistribution.Infrastructure.Services.Distribution;
using FaizaDistribution.Infrastructure.Settings;
using FaizaDistribution.Infrastructure.Analytics;
using FaizaDistribution.Infrastructure.Automation;
using FaizaDistribution.Application.Analytics;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FaizaDistribution.Infrastructure;

public static class DependencyInjection
{
    private const string ApplicationName = "FaizaCash";
    private const string ConnectionStringName = "CashDb";

    /// <summary>Database, identity, ledger, backups and PDF services of the Infrastructure layer.</summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<JwtSettings>(configuration.GetSection(JwtSettings.SectionName));
        services.Configure<RefreshCookieSettings>(configuration.GetSection(RefreshCookieSettings.SectionName));
        services.Configure<SecuritySettings>(configuration.GetSection(SecuritySettings.SectionName));
        services.Configure<BackupSettings>(configuration.GetSection(BackupSettings.SectionName));
        services.Configure<AssistantSettings>(configuration.GetSection(AssistantSettings.SectionName));

        var connectionString = configuration.GetConnectionString(ConnectionStringName)
            ?? throw new InvalidOperationException("CashDb is not configured.");
        services.AddDbContext<CashDb>(options => options.UseNpgsql(connectionString));

        services.AddScoped<Audit>();
        services.AddScoped<TokenIssuer>();
        AddDataProtection(services, configuration);
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<TwoFactor>();
        services.AddSingleton<RecoveryLinks>();

        services.AddScoped<ICashboxAccess, CashboxAccessService>();
        services.AddSingleton<BackupService>();
        services.AddHostedService<BackupScheduler>();
        // The audit journal hash chain is sealed in the background (V8.1).
        services.AddHostedService<AuditSealService>();
        services.AddScoped<IBalanceService, BalanceService>();
        services.AddScoped<IApprovalPolicy, ApprovalPolicy>();
        services.AddScoped<IBankingService, BankingService>();
        services.AddScoped<ICashTransitService, CashTransitService>();
        services.AddScoped<ISettlementService, SettlementService>();
        services.AddScoped<PaymentRequestService>();
        services.AddScoped<ILedgerService, LedgerService>();
        services.AddScoped<ITransferService, TransferService>();
        services.Configure<AnalyticsSettings>(configuration.GetSection(AnalyticsSettings.SectionName));
        services.AddMemoryCache();
        services.AddSingleton<AnalyticsCache>();
        services.AddScoped<AnalyticsService>();
        services.AddScoped<BiService>();
        services.AddSingleton<AssistantGate>();
        services.AddScoped<AssistantService>();
        services.AddScoped<IDistributionAnalyticsSource, WarehouseAnalyticsSource>();
        // Предел запроса задаёт Assistant:TimeoutSeconds (1–120 с) в AssistantService; здесь лишь страховочный верхний предел.
        services.AddHttpClient("ollama", client => client.Timeout = TimeSpan.FromSeconds(125));
        services.AddSingleton<IPdfReport, PdfReport>();
        services.AddDistribution(configuration);
        services.AddAutomation(configuration);
        return services;
    }

    /// <summary>
    /// Keys sign password recovery links and encrypt second-factor secrets,
    /// so a container needs a persistent key directory (<c>DataProtection:KeysDirectory</c>).
    /// </summary>
    private static void AddDataProtection(IServiceCollection services, IConfiguration configuration)
    {
        var protection = services.AddDataProtection().SetApplicationName(ApplicationName);
        if (configuration["DataProtection:KeysDirectory"] is { Length: > 0 } keysDirectory)
            protection.PersistKeysToFileSystem(Directory.CreateDirectory(keysDirectory));
    }
}
