using KuyumSmart.Infrastructure.Data.Interceptors;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace KuyumSmart.Infrastructure.Data;

public static class DatabaseServiceExtensions
{
    /// <summary>
    /// The command timeout of the design-time tools (<c>dotnet ef database update</c>), in seconds: a migration runs
    /// under app_offline, and a large backfill must not be cut at the request default of 30 s.
    /// </summary>
    internal const int DesignTimeCommandTimeoutSeconds = 600;

    public static IServiceCollection AddDatabase(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment env
    )
    {
        // Register interceptors
        services.AddScoped<AuditableEntityInterceptor>();
        services.AddScoped<SoftDeleteInterceptor>();
        services.AddScoped<TenantEntityInterceptor>();
        services.AddScoped<OrderChangeInterceptor>();

        services.AddDbContext<ApplicationDbContext>(
            (serviceProvider, options) =>
            {
                var connectionStringName = env.IsProduction() ? "ProdConnection" : "TestConnection";
                var connectionString = configuration.GetConnectionString(connectionStringName);
                options.UseSqlServer(
                    connectionString,
                    sqlOptions =>
                    {
                        // Connection resiliency: retries transient SQL Server / Azure SQL failures
                        // (deadlocks, timeouts, dropped connections). Microsoft-recommended default for
                        // cloud SQL — see learn.microsoft.com/ef/core/miscellaneous/connection-resiliency.
                        //
                        // IMPORTANT: with retry enabled, any handler that opens a manual transaction via
                        // BeginTransactionAsync MUST wrap the whole unit in Database.CreateExecutionStrategy()
                        // .ExecuteAsync(...), otherwise EF throws "does not support user-initiated transactions".
                        // The retrying strategy replays the entire delegate on a transient failure, so
                        // non-idempotent side effects (e.g. S3 uploads) must stay outside the retried block.
                        sqlOptions.EnableRetryOnFailure(
                            maxRetryCount: 5,
                            maxRetryDelay: TimeSpan.FromSeconds(10),
                            errorNumbersToAdd: null
                        );

                        if (EF.IsDesignTime)
                            sqlOptions.CommandTimeout(DesignTimeCommandTimeoutSeconds);
                    }
                );

                // Add interceptors
                options.AddInterceptors(
                    serviceProvider.GetRequiredService<AuditableEntityInterceptor>(),
                    serviceProvider.GetRequiredService<SoftDeleteInterceptor>(),
                    serviceProvider.GetRequiredService<TenantEntityInterceptor>(),
                    serviceProvider.GetRequiredService<OrderChangeInterceptor>()
                );

                if (env.IsDevelopment())
                    options.EnableDetailedErrors();

                if (LogsSensitiveData(configuration, env))
                    options.EnableSensitiveDataLogging();
            }
        );

        // Register the interface for Clean Architecture
        services.AddScoped<IApplicationDbContext>(provider => provider.GetRequiredService<ApplicationDbContext>());

        return services;
    }

    /// <summary>
    /// Whether EF logs every SQL parameter. It would write a customer's TC number, address and signature into the log, and the
    /// test site runs as Development — so it is off until <c>Database:SensitiveDataLogging</c> (in <c>.env</c>:
    /// <c>Database__SensitiveDataLogging=true</c>) turns it on, and never anywhere but Development.
    /// </summary>
    public static bool LogsSensitiveData(IConfiguration configuration, IHostEnvironment env) =>
        env.IsDevelopment() && configuration.GetValue<bool>("Database:SensitiveDataLogging");
}
