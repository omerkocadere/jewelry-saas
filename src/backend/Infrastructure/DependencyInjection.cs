using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.PriceScreens.Common;
using KuyumSmart.Infrastructure.Authentication;
using KuyumSmart.Infrastructure.Configuration;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Identity;
using KuyumSmart.Infrastructure.Localization;
using KuyumSmart.Infrastructure.Services;
using KuyumSmart.Infrastructure.Services.AiStudio;
using KuyumSmart.Infrastructure.Services.Background;
using KuyumSmart.Infrastructure.Services.Caching;
using KuyumSmart.Infrastructure.Services.Compliance;
using KuyumSmart.Infrastructure.Services.ExchangeRates;
using KuyumSmart.Infrastructure.Services.Invoicing;
using KuyumSmart.Infrastructure.Services.Marketplace;
using KuyumSmart.Infrastructure.Services.OrderTracking;
using KuyumSmart.Infrastructure.Services.PriceScreens;
using KuyumSmart.Infrastructure.Tenancy;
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

        // Dual-stack endpoints (s3.dualstack.{region}.amazonaws.com) rather than the default
        // s3.{region}.amazonaws.com. Since 2026-08-11 a Türk Telekom (AS9121) middlebox intercepts TLS
        // to the plain eu-north-1 S3 hostname and answers the ClientHello with a plaintext HTTP 307 to
        // its own landing page, so every upload fails with "Cannot determine the frame size or a
        // corrupted frame was received". The filter keys on the SNI hostname, and the dual-stack name is
        // not on its list. Same bucket, region, data and cost; the dual-stack hostname also publishes A
        // records, so IPv4-only hosts reach it unchanged. Revert once the carrier clears the block.
        var awsOptions = configuration.GetAWSOptions();
        awsOptions.DefaultClientConfig.UseDualstackEndpoint = true;
        services.AddDefaultAWSOptions(awsOptions);
        services.AddInfrastructureServices();
        services.AddInfrastructureOptions();
        services.AddLocalizationServices();
        services.AddDataScope();
        services.AddDatabase(configuration, env);
        services.AddAuthenticationServices();
        services.AddIdentityServices(env);

        // Singleton bus for QR-scan SSE event delivery.
        services.AddSingleton<IQrScanEventBus, QrScanEventBus>();

        // Singleton bus for per-user notification SSE delivery (multi-tab aware).
        services.AddSingleton<INotificationEventBus, NotificationEventBus>();

        // One table of waiting pairing codes for the whole process: a TV opens a code on one request
        // and a phone claims it on another.
        services.AddSingleton<IPriceScreenPairings, PriceScreenPairings>();

        // The rate feed's version: one per process, moved by the watcher, read by the rate snapshot's key
        // and awaited by every open price-screen stream.
        services.AddSingleton<RateFeed>();
        services.AddSingleton<IRateFeed>(provider => provider.GetRequiredService<RateFeed>());

        // One table of rate locks for the whole process: a basket's lock is opened on one request and
        // read by the ones that price the basket and by its fiş.
        services.AddSingleton<RateLocks>();

        // Registered here because QR scan has no feature extension of its own; a service whose feature does own
        // one belongs in it (AiStudioJobSweeper lives in AddAiStudioInfrastructure). Must always run on the server
        // — orphaned QR sessions would otherwise permanently block their store; only a second process on the same
        // database leaves it to the server (BackgroundWork). Note: BusinessMetricsService belongs in
        // OpenTelemetryExtensions, behind the OTel guard, where its registration is commented out: it does not run.
        if (BackgroundWork.IsEnabled(configuration))
            services.AddHostedService<QrScanAutoCancelService>();

        // Stands in for the price feed until the real one exists. Guards itself on Development AND
        // ExchangeRate:UseDevFeed, so registering it unconditionally here is safe.
        services.AddHostedService<DevExchangeRateFeedService>();

        // One poll of the rate table's newest id per second, for the whole process — see the type. Its
        // health is on /healthz beside it, registered here because the check reads the watcher's own feed.
        services.AddHostedService<RateFeedWatcher>();
        services.AddHealthChecks().AddCheck<RateFeedHealthCheck>("rate-feed");

        services.AddHangfireInfrastructure(configuration, env);
        services.AddAiStudioInfrastructure(configuration);
        services.AddMarketplaceInfrastructure();
        services.AddInvoicingInfrastructure();
        services.AddComplianceInfrastructure();
        services.AddOrderTrackingInfrastructure();

        return services;
    }
}
