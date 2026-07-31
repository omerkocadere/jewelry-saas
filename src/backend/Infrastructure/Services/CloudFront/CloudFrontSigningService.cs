using System.Collections.Concurrent;
using Amazon.CloudFront;
using KuyumSmart.Application.Common.DTOs;
using KuyumSmart.Domain.Products;
using KuyumSmart.Infrastructure.Configuration;

namespace KuyumSmart.Infrastructure.Services.CloudFront;

/// <summary>
/// Generates CloudFront signed URLs using a canned policy via <see cref="AmazonCloudFrontUrlSigner"/>.
/// When CloudFront is not configured (<see cref="AwsOptions.CloudFront"/> is null),
/// falls back to direct S3 virtual-hosted-style URLs for local development.
/// Cross-field validity (PrivateKeyPem required) and PEM well-formedness are enforced at app startup by
/// <see cref="CloudFrontOptions.Validate"/> via <c>ValidateOnStart()</c> — by the time this service is
/// constructed, a non-null <see cref="AwsOptions.CloudFront"/> is guaranteed fully configured.
/// </summary>
public sealed class CloudFrontSigningService : ICloudFrontSigningService
{
    private readonly AwsOptions _awsOptions;
    private readonly SigningContext? _signing;

    public CloudFrontSigningService(IOptions<AwsOptions> awsOptions)
    {
        _awsOptions = awsOptions.Value;
        var cf = _awsOptions.CloudFront;

        if (cf is not null)
        {
            // Normalize literal \n sequences produced by Azure App Service / environment variables
            // where a multi-line value is stored as the two-char sequence backslash+n.
            var normalizedPem = cf.PrivateKeyPem!.Replace("\\n", "\n");
            _signing = new SigningContext(cf, normalizedPem);
        }
    }

    /// <inheritdoc />
    public ProductImageUrls GetSignedImageUrls(string imageKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(imageKey);

        if (_signing is null)
            return BuildVariantUrls(suffix => BuildS3Url($"{imageKey}{suffix}"));

        var expiresOn = DailyExpiry();
        var domain = _signing.Options.DomainName;
        return BuildVariantUrls(suffix => SignCanned($"https://{domain}/{imageKey}{suffix}", expiresOn));
    }

    /// <inheritdoc />
    public string GetSignedUrl(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        if (_signing is null)
            return BuildS3Url(key);

        return SignCanned($"https://{_signing.Options.DomainName}/{key}", DailyExpiry());
    }

    /// <summary>
    /// Daily-snap expiry: midnight UTC of the next day. All requests on the same UTC day produce identical
    /// (cacheable) signed URLs.
    /// </summary>
    private static DateTime DailyExpiry()
    {
        var utcNow = DateTimeOffset.UtcNow;
        return new DateTimeOffset(utcNow.Year, utcNow.Month, utcNow.Day, 0, 0, 0, TimeSpan.Zero).AddDays(1).UtcDateTime;
    }

    /// <summary>Most distinct URLs memoized per UTC day. A guard against a crawl over a huge catalog pinning
    /// unbounded memory in a singleton, not a tuning knob: real traffic (a 24-tile gallery page, a 20-row product
    /// grid × 4 variants) sits three orders of magnitude below it. Past the cap, signing simply goes uncached —
    /// no eviction churn, no thrash.</summary>
    private const int MaxCachedUrlsPerDay = 20_000;

    private DailyUrlCache _urlCache = new(DateTime.MinValue);

    /// <summary>
    /// Signs a URL, reusing the result for the rest of the UTC day. <see cref="AmazonCloudFrontUrlSigner"/>
    /// re-reads the PEM and re-imports the RSA key on EVERY call, and callers sign in bulk — the AI Studio
    /// library signs up to 48 URLs per page (24 assets × asset + source) and every infinite-scroll page and
    /// filter change repeats it; product queries sign 4 variants per row. Because <see cref="DailyExpiry"/>
    /// snaps every caller in the same day to one expiry, those signatures are byte-identical, so the cache is a
    /// pure win with no behaviour change — it just stops re-deriving the same string.
    /// </summary>
    private string SignCanned(string url, DateTime expiresOn)
    {
        // Day rollover (and first use): swap in a fresh table so yesterday's now-expired URLs can't be served.
        // A racing thread may build a second table and lose the swap — harmless, it re-signs into the winner.
        var cache = _urlCache;
        if (cache.ExpiresOn != expiresOn)
        {
            cache = new DailyUrlCache(expiresOn);
            _urlCache = cache;
        }

        if (cache.Urls.TryGetValue(url, out var cached))
            return cached;

        var signed = SignUncached(url, expiresOn);
        if (cache.Urls.Count < MaxCachedUrlsPerDay)
            cache.Urls[url] = signed;
        return signed;
    }

    private string SignUncached(string url, DateTime expiresOn)
    {
        using var reader = new StringReader(_signing!.NormalizedPem);
        return AmazonCloudFrontUrlSigner.GetCannedSignedURL(url, reader, _signing.Options.KeyPairId, expiresOn);
    }

    /// <summary>One day's worth of memoized signatures. Held as a single swappable object so the rollover is one
    /// atomic reference write rather than a clear racing against concurrent readers.</summary>
    private sealed class DailyUrlCache(DateTime expiresOn)
    {
        public DateTime ExpiresOn { get; } = expiresOn;

        public ConcurrentDictionary<string, string> Urls { get; } = new(StringComparer.Ordinal);
    }

    private string BuildS3Url(string key) =>
        $"https://{_awsOptions.S3.BucketName}.s3.{_awsOptions.Region}.amazonaws.com/{key}";

    private static ProductImageUrls BuildVariantUrls(Func<string, string> urlForSuffix) =>
        new()
        {
            Small = urlForSuffix(ProductImageVariant.Small.Suffix()),
            Medium = urlForSuffix(ProductImageVariant.Medium.Suffix()),
            Large = urlForSuffix(ProductImageVariant.Large.Suffix()),
            Source = urlForSuffix(ProductImageVariant.Source.Suffix()),
        };

    private sealed record SigningContext(CloudFrontOptions Options, string NormalizedPem);
}
