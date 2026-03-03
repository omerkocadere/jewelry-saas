using Amazon.S3;
using KuyumSmart.Application.Admin.ShortCodes;
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Infrastructure.Authentication;
using KuyumSmart.Infrastructure.Configuration;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Data.Seeders;
using KuyumSmart.Infrastructure.Identity;
using KuyumSmart.Infrastructure.Localization;
using KuyumSmart.Infrastructure.Services;
using KuyumSmart.Infrastructure.Services.Caching;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        IWebHostEnvironment env
    )
    {
        // Distributed cache: in-memory for development, swap for Redis in production.
        // AddStackExchangeRedisCache() before AddHybridCache() activates the L2 Redis tier
        // without any code changes in the application layer.
        services.AddDistributedMemoryCache();

        // HybridCache: L1 (in-process MemoryCache, managed internally) + L2 (IDistributedCache)
        // with built-in stampede protection and tag-based invalidation.
        // No separate AddMemoryCache() is needed — HybridCache manages its own L1 tier.
        // DefaultEntryOptions MUST be set explicitly: if left null, HybridCache sends no TTL
        // to the distributed cache (Redis), causing entries to accumulate indefinitely.
        services.AddHybridCache(options =>
        {
            options.DefaultEntryOptions = new HybridCacheEntryOptions
            {
                Expiration = TimeSpan.FromMinutes(30), // L2 (distributed) TTL
                LocalCacheExpiration = TimeSpan.FromMinutes(10), // L1 (in-process) TTL — must be ≤ L2
            };
        });

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<ICacheService, HybridCacheService>();

        // Subscription services (SubscriptionLimitService is in Application layer)
        services.AddScoped<ISubscriptionStatusService, CachedSubscriptionStatusService>();

        // Exchange rate service (V_Rates business logic in C#)
        services.AddScoped<IExchangeRateService, ExchangeRateService>();

        // Short code encoding/decoding service (Sqids)
        services.AddSingleton<IShortCodeService, ShortCodeService>();

        // AWS S3 image service
        services.AddAWSService<IAmazonS3>();
        services.AddScoped<IS3ImageService, S3ImageService>();

        // QR code generation service
        services.AddScoped<IQRCodeService, QRCodeService>();

        // Thermal label generation service
        services.AddScoped<ILabelGenerationService, ThermalLabelService>();

        // Configuration options
        services.Configure<SuperAdminOptions>(configuration.GetSection(SuperAdminOptions.SectionName));
        services
            .AddOptions<SubscriptionOptions>()
            .BindConfiguration(SubscriptionOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services
            .AddOptions<ExchangeRateOptions>()
            .BindConfiguration(ExchangeRateOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services
            .AddOptions<ShortCodeOptions>()
            .BindConfiguration(ShortCodeOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services
            .AddOptions<AwsOptions>()
            .BindConfiguration(AwsOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services
            .AddOptions<ImageOptions>()
            .BindConfiguration(ImageOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // JSON localization — file I/O belongs in Infrastructure, not Application.
        // PATH RESOLUTION: IStringLocalizer<SharedErrors> where SharedErrors is in KuyumSmart.Infrastructure.Localization
        //   Full name  : KuyumSmart.Infrastructure.Localization.SharedErrors
        //   Assembly   : KuyumSmart.Infrastructure → strip → Localization.SharedErrors
        //   Dots→slash : → Localization/SharedErrors
        //   + option   : → Resources/Localization/SharedErrors
        //   + culture  : → Resources/Localization/SharedErrors.tr.json
        services.AddJsonLocalization(options => options.ResourcesPath = ["Resources"]);

        // Error localization — resolves Error.Code to a language-specific string from JSON resources
        services.AddSingleton<IErrorLocalizer, ErrorLocalizer>();

        // Shared resource localization — resolves UI labels and static reference data (e.g., category names)
        // Uses SharedResources.{tr|en|de}.json — intentionally separate from SharedErrors to avoid
        // mixing error messages and application strings in the same resource file.
        services.AddSingleton<ISharedLocalizer, SharedLocalizer>();

        // Validation localization — provides localized WithMessage / WithName strings to FluentValidation validators
        services.AddSingleton<IValidationLocalizer, ValidationLocalizer>();

        services.AddDatabase(configuration, env);
        services.AddAuthenticationServices();
        services.AddIdentityServices(env);

        return services;
    }
}
