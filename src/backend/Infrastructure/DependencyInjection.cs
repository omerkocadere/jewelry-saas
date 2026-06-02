using Hangfire;
using Hangfire.SqlServer;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Infrastructure.Authentication;
using KuyumSmart.Infrastructure.Configuration;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Identity;
using KuyumSmart.Infrastructure.Localization;
using KuyumSmart.Infrastructure.Services;
using KuyumSmart.Infrastructure.Services.AiStudio;
using KuyumSmart.Infrastructure.Services.Background;
using KuyumSmart.Infrastructure.Services.Caching;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace KuyumSmart.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment env
    )
    {
        services.AddCachingServices();
        services.AddDefaultAWSOptions(configuration.GetAWSOptions());
        services.AddInfrastructureServices();
        services.AddInfrastructureOptions();
        services.AddLocalizationServices();
        services.AddDatabase(configuration, env);
        services.AddAuthenticationServices();
        services.AddIdentityServices(env);

        // Singleton bus for QR-scan SSE event delivery.
        services.AddSingleton<IQrScanEventBus, QrScanEventBus>();

        // Singleton bus for per-user notification SSE delivery (multi-tab aware).
        services.AddSingleton<INotificationEventBus, NotificationEventBus>();

        // Hosted services. Note: BusinessMetricsService is registered conditionally inside
        // OpenTelemetryExtensions (only when OTel is enabled). QrScanAutoCancelService must
        // always run — orphaned QR sessions would otherwise permanently block their store.
        services.AddHostedService<QrScanAutoCancelService>();

        // Hangfire (SQL-backed) — durable background orchestration for the AI Studio render pipeline and the
        // recurring credit-lot expiry sweep. Shares the application database; Hangfire auto-creates its own
        // [HangFire] schema on first run, so no EF migration is involved.
        var hangfireConnection = configuration.GetConnectionString(
            env.IsProduction() ? "ProdConnection" : "TestConnection"
        );
        services.AddHangfire(config =>
            config
                .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
                .UseSimpleAssemblyNameTypeSerializer()
                .UseRecommendedSerializerSettings()
                .UseSqlServerStorage(
                    hangfireConnection,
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

        // AI Studio credit wallet + recurring expiry sweep (registered as a Hangfire RecurringJob in Program.cs).
        services.AddScoped<IAiStudioCreditService, CreditWalletService>();
        services.AddScoped<ICreditExpirySweeper, CreditExpirySweeper>();

        // AI Studio render pipeline. The image provider is config-selectable; Stub is the default for development and testing,
        // and the real fal.ai provider is wired only when AiStudio:Provider=FalAi with a key present.
        var providerKind = configuration.GetValue<AiImageProviderKind>($"{AiStudioOptions.SectionName}:Provider");
        if (providerKind == AiImageProviderKind.FalAi)
        {
            var apiKey = configuration[$"{AiStudioOptions.SectionName}:FalAi:ApiKey"];
            if (string.IsNullOrWhiteSpace(apiKey))
                throw new InvalidOperationException(
                    "AiStudio:Provider is FalAi but AiStudio:FalAi:ApiKey is not set. "
                        + "Set it via 'dotnet user-secrets' (development) or an environment variable (production)."
                );

            // Plain typed client: each fal call is short (the long wait is our own poll loop, which
            // already tolerates transient errors until its deadline), and the submit POST is one-shot —
            // deliberately not retried so a network blip can't create a second, billed render. A resilience
            // handler can be layered later if needed.
            services.AddHttpClient<IAiImageProvider, FalAiImageProvider>(client =>
            {
                client.Timeout = TimeSpan.FromSeconds(120);
                client.DefaultRequestHeaders.Add("Authorization", $"Key {apiKey}");
            });
        }
        else
        {
            services.AddScoped<IAiImageProvider, StubAiImageProvider>();
        }

        services.AddScoped<IAiStudioStorage, AiStudioStorage>();
        services.AddScoped<IPromptComposer, PromptComposer>();

        // Render job orchestration: the create handler enqueues via IAiStudioJobQueue; Hangfire invokes the
        // runner. Both scoped so each job execution gets its own DbContext + providers (Hangfire opens a scope).
        services.AddScoped<IAiStudioJobQueue, AiStudioJobQueue>();
        services.AddScoped<IAiStudioJobRunner, AiStudioJobRunner>();

        return services;
    }
}
