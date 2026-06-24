using Amazon.CloudFront;
using KuyumSmart.Application.Common.DTOs;
using KuyumSmart.Infrastructure.Configuration;
using KuyumSmart.Infrastructure.Services.Images;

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

    private string SignCanned(string url, DateTime expiresOn)
    {
        using var reader = new StringReader(_signing!.NormalizedPem);
        return AmazonCloudFrontUrlSigner.GetCannedSignedURL(url, reader, _signing.Options.KeyPairId, expiresOn);
    }

    private string BuildS3Url(string key) =>
        $"https://{_awsOptions.S3.BucketName}.s3.{_awsOptions.Region}.amazonaws.com/{key}";

    private static ProductImageUrls BuildVariantUrls(Func<string, string> urlForSuffix) =>
        new()
        {
            Small = urlForSuffix(ImageVariantSuffixes.Small),
            Medium = urlForSuffix(ImageVariantSuffixes.Medium),
            Large = urlForSuffix(ImageVariantSuffixes.Large),
            Source = urlForSuffix(ImageVariantSuffixes.Source),
        };

    private sealed record SigningContext(CloudFrontOptions Options, string NormalizedPem);
}
