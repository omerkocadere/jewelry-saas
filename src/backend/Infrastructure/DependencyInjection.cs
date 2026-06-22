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

        services.AddHangfireInfrastructure(configuration, env);
        services.AddAiStudioInfrastructure(configuration);

        return services;
    }
}
