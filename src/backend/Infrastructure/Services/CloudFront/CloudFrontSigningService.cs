using System.Security.Cryptography;
using Amazon.CloudFront;
using KuyumSmart.Infrastructure.Configuration;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Infrastructure.Services.CloudFront;

/// <summary>
/// Generates CloudFront signed URLs using a canned policy via <see cref="AmazonCloudFrontUrlSigner"/>.
/// When CloudFront is not configured (<see cref="AwsOptions.CloudFront"/> is null),
/// falls back to direct S3 virtual-hosted-style URLs for local development.
/// </summary>
public sealed class CloudFrontSigningService : ICloudFrontSigningService
{
    private readonly AwsOptions _awsOptions;
    private readonly CloudFrontOptions? _cfOptions;
    private readonly string? _normalizedPem;

    public CloudFrontSigningService(IOptions<AwsOptions> awsOptions)
    {
        _awsOptions = awsOptions.Value;
        var cf = _awsOptions.CloudFront;

        // CloudFront is optional: absent section means development fallback to direct S3 URLs.
        // Partial configuration (DomainName/KeyPairId present but PrivateKeyPem missing) is always
        // a misconfiguration — fail fast on first resolution rather than silently serving unsigned URLs.
        if (cf is not null)
        {
            var hasEndpoint = !string.IsNullOrWhiteSpace(cf.DomainName) || !string.IsNullOrWhiteSpace(cf.KeyPairId);
            var hasKey = !string.IsNullOrWhiteSpace(cf.PrivateKeyPem);

            if (hasEndpoint && !hasKey)
                throw new InvalidOperationException(
                    "CloudFront is partially configured: DomainName or KeyPairId is set but PrivateKeyPem is missing. "
                        + "Set AWS__CloudFront__PrivateKeyPem via the .env file (development) or environment variable (production)."
                );

            if (hasEndpoint)
            {
                // Normalize literal \n sequences produced by Azure App Service / environment variables
                // where a multi-line value is stored as the two-char sequence backslash+n.
                var normalized = cf.PrivateKeyPem!.Replace("\\n", "\n");

                // Validate PEM format at startup — throws CryptographicException if malformed.
                using var rsa = RSA.Create();
                rsa.ImportFromPem(normalized.AsSpan());

                _cfOptions = cf;
                _normalizedPem = normalized;
            }
        }
    }

    /// <inheritdoc />
    public ProductImageUrls GetSignedImageUrls(string imageKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(imageKey);

        if (_cfOptions is null)
            return BuildS3FallbackUrls(imageKey);

        // Daily-snap expiry: all requests on the same UTC day produce identical URLs.
        var utcNow = DateTimeOffset.UtcNow;
        var expiresOn = new DateTimeOffset(utcNow.Year, utcNow.Month, utcNow.Day, 0, 0, 0, TimeSpan.Zero)
            .AddDays(1)
            .UtcDateTime;
        var domain = _cfOptions.DomainName;

        return new ProductImageUrls
        {
            Small = SignCanned($"https://{domain}/{imageKey}_small.webp", expiresOn),
            Medium = SignCanned($"https://{domain}/{imageKey}_medium.webp", expiresOn),
            Large = SignCanned($"https://{domain}/{imageKey}_large.webp", expiresOn),
            Source = SignCanned($"https://{domain}/{imageKey}_source.webp", expiresOn),
        };
    }

    private string SignCanned(string url, DateTime expiresOn)
    {
        using var reader = new StringReader(_normalizedPem!);
        return AmazonCloudFrontUrlSigner.GetCannedSignedURL(url, reader, _cfOptions!.KeyPairId, expiresOn);
    }

    private ProductImageUrls BuildS3FallbackUrls(string imageKey)
    {
        var baseUrl = $"https://{_awsOptions.S3.BucketName}.s3.{_awsOptions.Region}.amazonaws.com/{imageKey}";
        return new ProductImageUrls
        {
            Small = $"{baseUrl}_small.webp",
            Medium = $"{baseUrl}_medium.webp",
            Large = $"{baseUrl}_large.webp",
            Source = $"{baseUrl}_source.webp",
        };
    }
}
