using Amazon.S3;
using KuyumSmart.Application.Common.Interfaces.Security;
using KuyumSmart.Infrastructure.Configuration;
using KuyumSmart.Infrastructure.Services.CloudFront;
using KuyumSmart.Infrastructure.Services.ExchangeRates;
using KuyumSmart.Infrastructure.Services.Images;
using KuyumSmart.Infrastructure.Services.Label;
using KuyumSmart.Infrastructure.Services.Products;
using KuyumSmart.Infrastructure.Services.QRCode;
using KuyumSmart.Infrastructure.Services.Security;
using KuyumSmart.Infrastructure.Services.ShortCode;
using KuyumSmart.Infrastructure.Services.Storage;
using KuyumSmart.Infrastructure.Services.Valuation;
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
        // RateStore is the only reader of the windowed, cached snapshot the pricing methods use;
        // Scoped because it holds the DbContext. ExchangeRateService does not take one — it resolves
        // one per load from a scope of its own, because HybridCache's shared load outlives the
        // request that started it and must not read through that request's disposed context.
        // ExchangeRateService still reads the table directly, but only for the single freshness-blind
        // row GetLastKnownMetalGramRateAsync serves — RateStore's window is exactly what that read
        // must ignore.
        services.AddScoped<RateStore>();
        services.AddScoped<IExchangeRateService, ExchangeRateService>();

        // Scoped so the per-request memo has a lifetime; the catalog itself lives in HybridCache,
        // which is Singleton, so the DB read happens once per TTL window across all requests.
        services.AddScoped<IGoldCoinCatalog, GoldCoinCatalogReader>();

        // Short code encoding/decoding service (Sqids)
        services.AddSingleton<IShortCodeService, ShortCodeService>();

        // AWS S3 image service
        services.AddAWSService<IAmazonS3>();
        // Provider-agnostic object storage seam (S3 today, R2-swappable later) — the single place that
        // talks to the storage SDK. Scoped to match the SDK client's lifetime registered by AddAWSService.
        //
        // Registered behind EnvironmentScopedObjectStorage rather than directly: test and production share one
        // bucket and the test database is restored from production, so a test environment holds keys belonging
        // to production and an ordinary delete there would destroy live files. The decorator confines every
        // mutation to this environment's own prefixes; reads stay open so restored data still displays.
        //
        // S3ObjectStorage is registered under its own concrete type and never as IObjectStorage, so the port has
        // exactly one answer and no caller can ask for the undecorated one. That closes our seam, not the bucket:
        // IAmazonS3 above stays publicly resolvable, so this guards the storage port rather than S3 itself —
        // bucket policy or per-environment credentials are what would make it a boundary the provider enforces.
        services.AddScoped<S3ObjectStorage>();
        services.AddScoped<IObjectStorage>(sp => new EnvironmentScopedObjectStorage(
            sp.GetRequiredService<S3ObjectStorage>(),
            sp.GetRequiredService<IOptions<AwsOptions>>(),
            sp.GetRequiredService<ILogger<EnvironmentScopedObjectStorage>>()
        ));
        services.AddScoped<IProductImageService, ProductImageService>();
        services.AddScoped<ITenantLogoStorage, TenantLogoStorage>();

        // CloudFront signed URL service — Singleton: RSA parameters imported once, per-call RSA instances
        // ensure thread safety. Falls back to direct S3 URLs when AWS:CloudFront is not configured.
        services.AddSingleton<ICloudFrontSigningService, CloudFrontSigningService>();

        // QR code generation service — stateless and thread-safe (see QRCodeService XML doc)
        services.AddSingleton<IQRCodeService, QRCodeService>();

        // Thermal label generation service — stateless (injecting IQRCodeService, IOptions<LabelOptions> and ILogger only).
        // QuestPDF's licence is set on first use (QuestPdfRuntime), not here: setting it loads the native libraries,
        // and a deploy missing them must not keep the whole API from starting.
        services.AddSingleton<ILabelGenerationService, ThermalLabelService>();

        // ZPL label renderer for Zebra RFID printers — stateless, only depends on IOptions<LabelOptions>.
        services.AddSingleton<IZplLabelRenderer, ZplLabelRenderer>();

        // Cloudflare Turnstile verification — typed HttpClient with a short timeout so a slow siteverify
        // can't stall a registration; the verifier fails closed on timeout. See TurnstileVerifier.
        services.AddHttpClient<ITurnstileVerifier, TurnstileVerifier>(client =>
            client.Timeout = TimeSpan.FromSeconds(10)
        );

        // Encrypts secrets a tenant hands us (an ikas client secret) before they are stored — stateless over
        // the platform key, so one instance serves every request. See AesGcmSecretProtector for why not Data Protection.
        services.AddSingleton<ISecretProtector, AesGcmSecretProtector>();

        return services;
    }
}
