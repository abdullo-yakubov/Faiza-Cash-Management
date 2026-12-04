using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FaizaDistribution.Infrastructure.Automation;

public static class AutomationModule
{
    /// <summary>Background jobs (read-only monitoring), their shared state and the runner.</summary>
    public static IServiceCollection AddAutomation(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<AutomationSettings>(configuration.GetSection(AutomationSettings.SectionName));
        services.AddSingleton<AutomationState>();
        services.AddSingleton<ServerErrorCounter>();
        services.AddSingleton<IAutomationJob, DebtControlJob>();
        services.AddSingleton<IAutomationJob, StockControlJob>();
        services.AddSingleton<IAutomationJob, OverduePurchaseOrdersJob>();
        services.AddSingleton<IAutomationJob, BackupMonitorJob>();
        services.AddSingleton<IAutomationJob, ErrorMonitorJob>();
        services.AddSingleton<IAutomationJob, AnalyticsRefreshJob>();
        services.AddSingleton<AutomationRunner>();
        services.AddHostedService(provider => provider.GetRequiredService<AutomationRunner>());
        return services;
    }
}
