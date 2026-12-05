using FaizaDistribution.Application;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FaizaDistribution.Infrastructure.Services.Distribution;

public static class DistributionModule
{
    /// <summary>Сервисы модуля V10 «Дистрибуция» (AGENT 03).</summary>
    public static IServiceCollection AddDistribution(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<IStockService, StockService>();
        services.AddScoped<StockDocumentService>();
        services.AddScoped<ProcurementService>();
        services.AddScoped<SalesService>();
        services.AddScoped<LogisticsService>();
        services.AddScoped<MarketingService>();
        return services;
    }
}
