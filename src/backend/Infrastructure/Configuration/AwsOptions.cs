using System.ComponentModel.DataAnnotations;

namespace KuyumSmart.Infrastructure.Configuration;

/// <summary>
/// AWS configuration options for S3 and other AWS services.
/// Bound from appsettings.json "AWS" section via IOptions pattern.
/// </summary>
public class AwsOptions
{
    /// <summary>
    /// AWS section name for configuration binding.
    /// </summary>
    public const string SectionName = "AWS";

    /// <summary>
    /// AWS region (e.g., "eu-central-1", "us-east-1").
    /// </summary>
    [Required]
    public required string Region { get; init; }

    /// <summary>
    /// S3-specific configuration options.
    /// </summary>
    [Required]
    [ValidateObjectMembers]
    public required S3Options S3 { get; init; }

    /// <summary>
    /// CloudFront signed URL configuration.
    /// Optional: when null, <see cref="ICloudFrontSigningService"/> falls back to direct S3 URLs.
    /// Required in production where the S3 bucket is private (OAC-only access).
    /// </summary>
    [ValidateObjectMembers]
    public CloudFrontOptions? CloudFront { get; init; }
}

/// <summary>
/// S3-specific configuration options.
/// </summary>
public class S3Options
{
    /// <summary>
    /// S3 bucket name for image storage.
    /// </summary>
    [Required]
    public required string BucketName { get; init; }

    /// <summary>
    /// S3 key prefix used for all product image uploads.
    /// Override per environment to isolate data (e.g., "product-images-test" for non-production).
    /// Default: "product-images"
    /// <para>
    /// Allowed characters: letters, digits, hyphens. No leading or trailing slashes.
    /// </para>
    /// <para>
    /// WARNING: Changing this value in a running environment will not migrate existing images.
    /// All images already uploaded under the old prefix will remain accessible (stored keys in the DB
    /// are full paths), but new uploads will go to the new prefix. Never change this on a live tenant
    /// environment without a data migration plan.
    /// </para>
    /// </summary>
    [Required]
    public required string ImageKeyPrefix { get; init; }

    /// <summary>
    /// S3 key prefix for AI Studio generated assets (source + variations).
    /// Default: "ai-studio". Same character rules as <see cref="ImageKeyPrefix"/>
    /// (letters, digits, hyphens; no leading/trailing slashes).
    /// <para>
    /// Not <c>required</c>: it has a default so existing configuration keeps working.
    /// Override per environment to isolate data (e.g. "ai-studio-test" for non-production).
    /// </para>
    /// </summary>
    public string AiStudioKeyPrefix { get; init; } = "ai-studio";
}

/// <summary>
/// CloudFront signed URL configuration for private content delivery.
/// </summary>
public class CloudFrontOptions
{
    /// <summary>
    /// CloudFront distribution domain name (e.g., "d1234abcd.cloudfront.net").
    /// </summary>
    [Required]
    public required string DomainName { get; init; }

    /// <summary>
    /// CloudFront public key pair ID. Created when uploading the public key to CloudFront.
    /// </summary>
    [Required]
    public required string KeyPairId { get; init; }

    /// <summary>
    /// RSA-2048 private key in PEM format used for URL signing.
    /// Use <c>dotnet user-secrets</c> in development, environment variable in production.
    /// Example env var: <c>AWS__CloudFront__PrivateKeyPem</c>
    /// Required when <see cref="DomainName"/> or <see cref="KeyPairId"/> are set —
    /// the signing service throws <see cref="InvalidOperationException"/> on partial config.
    /// When the entire <see cref="CloudFrontOptions"/> section is absent, the service falls back to direct S3 URLs.
    /// </summary>
    public string? PrivateKeyPem { get; init; }
}
