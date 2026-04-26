using Amazon.S3;
using KuyumSmart.Infrastructure.Services.CloudFront;
using KuyumSmart.Infrastructure.Services.ExchangeRates;
using KuyumSmart.Infrastructure.Services.Label;
using KuyumSmart.Infrastructure.Services.QRCode;
using KuyumSmart.Infrastructure.Services.S3;
using KuyumSmart.Infrastructure.Services.ShortCode;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Infrastructure;

internal static class InfrastructureServicesExtensions
{
    internal static IServiceCollection AddInfrastructureServices(this IServiceCollection services)
    {
        // Exchange rate service (V_Rates business logic in C#)
        // HybridCache deduplicates concurrent DB queries: all requests within SnapshotCacheTtlSeconds
        // share one snapshot. The service stays Scoped (DbContext dependency); HybridCache is Singleton.
        services.AddHybridCache();
        services.AddScoped<IExchangeRateService, ExchangeRateService>();

        // Short code encoding/decoding service (Sqids)
        services.AddSingleton<IShortCodeService, ShortCodeService>();

        // AWS S3 image service
        services.AddAWSService<IAmazonS3>();
        services.AddScoped<IS3ImageService, S3ImageService>();

        // CloudFront signed URL service — Singleton: RSA parameters imported once, per-call RSA instances
        // ensure thread safety. Falls back to direct S3 URLs when AWS:CloudFront is not configured.
        services.AddSingleton<ICloudFrontSigningService, CloudFrontSigningService>();

        // QR code generation service — stateless and thread-safe (see QRCodeService XML doc)
        services.AddSingleton<IQRCodeService, QRCodeService>();

        // QuestPDF license must be set once before any document is compiled.
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

        // Thermal label generation service — stateless (injecting IQRCodeService, IOptions<LabelOptions> and ILogger only).
        services.AddSingleton<ILabelGenerationService, ThermalLabelService>();

        // ZPL label renderer for Zebra RFID printers — stateless, only depends on IOptions<LabelOptions>.
        services.AddSingleton<IZplLabelRenderer, ZplLabelRenderer>();

        return services;
    }
}
