using System.Security.Cryptography;
using System.Text;
using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Infrastructure.Configuration;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Infrastructure.Services.CloudFront;

/// <summary>
/// Generates CloudFront signed URLs using a canned policy with RSA-SHA1 signing.
/// </summary>
/// <remarks>
/// The RSA key is imported once at construction time (Singleton) to avoid per-request PEM parsing overhead.
/// When CloudFront is not configured (<see cref="AwsOptions.CloudFront"/> is null),
/// falls back to direct S3 virtual-hosted-style URLs for local development.
/// </remarks>
public sealed class CloudFrontSigningService : ICloudFrontSigningService, IDisposable
{
    private readonly AwsOptions _awsOptions;
    private readonly CloudFrontOptions? _cfOptions;
    private readonly RSA? _rsa;

    public CloudFrontSigningService(IOptions<AwsOptions> awsOptions)
    {
        _awsOptions = awsOptions.Value;
        var cf = _awsOptions.CloudFront;

        // CloudFront is optional: an absent section means development fallback to direct S3 URLs.
        // Partial configuration (DomainName/KeyPairId present but PrivateKeyPem missing) is always
        // a misconfiguration — fail fast rather than silently serving unsigned S3 URLs in production.
        if (cf is not null)
        {
            var hasEndpoint = !string.IsNullOrWhiteSpace(cf.DomainName) || !string.IsNullOrWhiteSpace(cf.KeyPairId);
            var hasKey = !string.IsNullOrWhiteSpace(cf.PrivateKeyPem);

            if (hasEndpoint && !hasKey)
                throw new InvalidOperationException(
                    "CloudFront is partially configured: DomainName or KeyPairId is set but PrivateKeyPem is missing. "
                        + "Set AWS__CloudFront__PrivateKeyPem via user-secrets (development) or environment variable (production)."
                );

            if (hasEndpoint)
            {
                _cfOptions = cf;
                _rsa = RSA.Create();
                // Throws CryptographicException at startup if the PEM is malformed — intentional fast-fail.
                _rsa.ImportFromPem(cf.PrivateKeyPem!.AsSpan());
            }
        }
    }

    /// <inheritdoc />
    public ProductImageUrls GetSignedImageUrls(string imageKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(imageKey);

        // Reject characters that break the hand-built policy JSON string.
        // The AWS SDK (AmazonCloudFrontUrlSigner) applies the same check in ValidatePolicyInput
        // (added in the 2025 JSON injection vulnerability fix).
        // S3 keys with these characters are legal but vanishingly rare; fast-fail is safe here.
        if (imageKey.Any(c => c == '"' || c == '\\' || char.IsControl(c)))
            throw new ArgumentException(
                "imageKey must not contain double quotes, backslashes, or control characters.",
                nameof(imageKey)
            );

        if (_rsa is null || _cfOptions is null)
            return BuildS3FallbackUrls(imageKey);

        // Daily-snap expiry: all requests on the same UTC day produce identical URLs.
        // Using DateTimeOffset arithmetic throughout avoids DateTimeKind.Unspecified footguns
        // that DateTime.UtcNow.Date introduces (Date property always returns Kind=Unspecified).
        var utcNow = DateTimeOffset.UtcNow;
        var expiresOn = new DateTimeOffset(utcNow.Year, utcNow.Month, utcNow.Day, 0, 0, 0, TimeSpan.Zero).AddDays(1);
        var domain = _cfOptions.DomainName;

        return new ProductImageUrls
        {
            Small = SignCanned($"https://{domain}/{imageKey}_small.jpg", expiresOn),
            Medium = SignCanned($"https://{domain}/{imageKey}_medium.jpg", expiresOn),
            Large = SignCanned($"https://{domain}/{imageKey}_large.jpg", expiresOn),
            Original = SignCanned($"https://{domain}/{imageKey}_original.jpg", expiresOn),
        };
    }

    /// <summary>
    /// Signs a URL using the CloudFront canned policy signing algorithm (RSA-SHA1, PKCS#1 v1.5).
    /// The canned policy is: <c>{"Statement":[{"Resource":"{url}","Condition":{"DateLessThan":{"AWS:EpochTime":{epoch}}}}]}</c>
    /// </summary>
    private string SignCanned(string url, DateTimeOffset expiresOn)
    {
        var epochSeconds = expiresOn.ToUnixTimeSeconds();
        var policy =
            $"{{\"Statement\":[{{\"Resource\":\"{url}\",\"Condition\":{{\"DateLessThan\":{{\"AWS:EpochTime\":{epochSeconds}}}}}}}]}}";

        var signatureBytes = _rsa!.SignData(
            Encoding.UTF8.GetBytes(policy),
            HashAlgorithmName.SHA1,
            RSASignaturePadding.Pkcs1
        );
        var urlSafeSignature = Convert
            .ToBase64String(signatureBytes)
            .Replace('+', '-')
            .Replace('=', '_')
            .Replace('/', '~');

        // _cfOptions is guaranteed non-null here: _rsa and _cfOptions are always co-assigned in the constructor.
        // The ! suppresses CS8602 because the compiler cannot verify the co-assignment invariant across method calls.
        return $"{url}?Expires={epochSeconds}&Signature={urlSafeSignature}&Key-Pair-Id={_cfOptions!.KeyPairId}";
    }

    /// <summary>
    /// Returns direct S3 virtual-hosted-style URLs when CloudFront is not configured.
    /// Only used in development environments where the S3 bucket is publicly accessible.
    /// </summary>
    private ProductImageUrls BuildS3FallbackUrls(string imageKey)
    {
        var baseUrl = $"https://{_awsOptions.S3.BucketName}.s3.{_awsOptions.Region}.amazonaws.com/{imageKey}";
        return new ProductImageUrls
        {
            Small = $"{baseUrl}_small.jpg",
            Medium = $"{baseUrl}_medium.jpg",
            Large = $"{baseUrl}_large.jpg",
            Original = $"{baseUrl}_original.jpg",
        };
    }

    public void Dispose() => _rsa?.Dispose();
}
