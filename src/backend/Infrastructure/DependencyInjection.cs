using Amazon.S3;
using KuyumSmart.Application.Admin.ShortCodes;
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Infrastructure.Authentication;
using KuyumSmart.Infrastructure.Configuration;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Data.Seeders;
using KuyumSmart.Infrastructure.Identity;
using KuyumSmart.Infrastructure.Services;
using KuyumSmart.Infrastructure.Services.Caching;
using Microsoft.AspNetCore.Hosting;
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
        // Register common infrastructure services
        services.AddMemoryCache();

        services.AddSingleton(TimeProvider.System);
        services.AddScoped<ICacheService, MemoryCacheService>();

        // Multi-tenancy services
        services.AddScoped<ITenantService, TenantService>();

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
            .AddOptions<ExchangeRateOptions>()
            .Bind(configuration.GetSection(ExchangeRateOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services
            .AddOptions<ShortCodeOptions>()
            .Bind(configuration.GetSection(ShortCodeOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services
            .AddOptions<AwsOptions>()
            .Bind(configuration.GetSection(AwsOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services
            .AddOptions<ImageOptions>()
            .Bind(configuration.GetSection(ImageOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.Configure<AwsOptions>(configuration.GetSection("AWS"));

        services.AddDatabase(configuration, env);
        services.AddAuthenticationServices();
        services.AddIdentityServices();

        return services;
    }
}
