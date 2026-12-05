using System.Globalization;
using FaizaDistribution.Api.Middleware;
using FaizaDistribution.Api.Settings;
using FaizaDistribution.Application;
using FaizaDistribution.Infrastructure;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FaizaDistribution.Api.Extensions;

public static class WebApplicationExtensions
{
    private const string TestEnvironment = "Test";
    private const string LanguageHeader = "X-Faiza-Language";
    private const string TajikLanguage = "tg";
    private const string ContentSecurityPolicy =
        "default-src 'self'; style-src 'self'; script-src 'self'; base-uri 'self'; frame-ancestors 'none'";

    /// <summary>Middleware order matters: errors and headers first, then CORS, request checks, limits, authentication and access.</summary>
    public static WebApplication UseApiPipeline(this WebApplication app)
    {
        app.UseForwardedHeaders();
        if (app.Environment.IsProduction() || app.Environment.IsStaging())
        {
            app.UseHttpsRedirection();
            app.UseHsts();
        }
        app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
        {
            app.Logger.LogError(context.Features.Get<IExceptionHandlerFeature>()?.Error, "Unhandled exception");
            context.RequestServices.GetService<FaizaDistribution.Infrastructure.Automation.ServerErrorCounter>()?.Increment();
            await Results.Problem("Внутренняя ошибка сервера.", statusCode: StatusCodes.Status500InternalServerError).ExecuteAsync(context);
        }));
        app.Use(async (context, next) =>
        {
            AddSecurityHeaders(context.Response.Headers);
            await next();
        });
        // Language of PDF, CSV and audit texts. Only a known value is accepted.
        app.Use((context, next) =>
        {
            if (context.Request.Headers[LanguageHeader] == TajikLanguage) CultureInfo.CurrentUICulture = Texts.Tajik;
            return next(context);
        });
        app.UseCors();
        app.UseMiddleware<RequestMiddleware>();
        app.UseRateLimiter();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseMiddleware<AccessMiddleware>();
        app.UseMiddleware<DirectoryCacheMiddleware>();
        return app;
    }

    /// <summary>
    /// Development and Test apply migrations on start. Other environments refuse to start with pending migrations:
    /// run the Migrator job first. Then the reference data and the first administrator are seeded.
    /// </summary>
    public static async Task InitializeDatabaseAsync(this WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CashDb>();
        if (IsDevelopmentOrTest(app.Environment))
            await db.Database.MigrateAsync();
        else if ((await db.Database.GetPendingMigrationsAsync()).Any())
            throw new InvalidOperationException("Database migrations are pending. Apply them using the deployment migration job before starting the API.");

        var seed = scope.ServiceProvider.GetRequiredService<IOptions<SeedSettings>>().Value;
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Seed");
        await ApiEndpoints.Seed(db, seed, logger);
    }

    public static WebApplication MapApiEndpoints(this WebApplication app)
    {
        // The API description is published only in development and tests.
        if (IsDevelopmentOrTest(app.Environment)) app.MapOpenApi();
        app.MapRecovery();
        app.MapAppleSignIn();
        app.MapCashApi(app.Configuration);
        return app;
    }

    private static bool IsDevelopmentOrTest(IHostEnvironment environment) =>
        environment.IsDevelopment() || environment.IsEnvironment(TestEnvironment);

    private static void AddSecurityHeaders(IHeaderDictionary headers)
    {
        headers["X-Content-Type-Options"] = "nosniff";
        headers["X-Frame-Options"] = "DENY";
        headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
        headers["Content-Security-Policy"] = ContentSecurityPolicy;
    }
}
