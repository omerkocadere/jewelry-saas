using Hangfire;
using Hangfire.SqlServer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace KuyumSmart.Infrastructure.Services.Background;

internal static class HangfireServiceExtensions
{
    // Hangfire (SQL-backed) — durable background orchestration for the AI Studio render pipeline and the
    // recurring credit-lot expiry sweep. Shares the application database; Hangfire auto-creates its own
    // [HangFire] schema on first run, so no EF migration is involved.
    internal static IServiceCollection AddHangfireInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment env
    )
    {
        var connection = HangfireSqlConnection.Tag(
            configuration.GetConnectionString(env.IsProduction() ? "ProdConnection" : "TestConnection")
        );
        services.AddHangfire(config =>
            config
                .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
                .UseSimpleAssemblyNameTypeSerializer()
                .UseRecommendedSerializerSettings()
                .UseSqlServerStorage(
                    connection,
                    new SqlServerStorageOptions
                    {
                        CommandBatchMaxTimeout = TimeSpan.FromMinutes(5),
                        SlidingInvisibilityTimeout = TimeSpan.FromMinutes(5),
                        QueuePollInterval = TimeSpan.Zero,
                        UseRecommendedIsolationLevel = true,
                        DisableGlobalLocks = true,
                    }
                )
        );
        services.AddHangfireServer();

        return services;
    }
}
