using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;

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
public class CloudFrontOptions : IValidatableObject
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
    /// Required whenever this <see cref="CloudFrontOptions"/> section is configured — validated, along with
    /// PEM well-formedness, at application startup (see <see cref="Validate"/>).
    /// When the entire section is absent, <see cref="ICloudFrontSigningService"/> falls back to direct S3 URLs.
    /// </summary>
    public string? PrivateKeyPem { get; init; }

    /// <summary>
    /// Enforces that <see cref="PrivateKeyPem"/> is present and a well-formed PEM-encoded RSA key whenever this
    /// section is bound. Runs as part of <c>ValidateOnStart()</c>, so misconfiguration fails at app startup
    /// rather than on the first signed-URL request.
    /// </summary>
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (string.IsNullOrWhiteSpace(PrivateKeyPem))
        {
            yield return new ValidationResult(
                "AWS:CloudFront:PrivateKeyPem is required when the CloudFront section is configured. "
                    + "Set it via the .env file (development) or environment variable (production).",
                [nameof(PrivateKeyPem)]
            );
            yield break;
        }

        var pemError = TryGetPemError(PrivateKeyPem);
        if (pemError is not null)
            yield return new ValidationResult(
                $"AWS:CloudFront:PrivateKeyPem is not a valid PEM-encoded RSA private key: {pemError}",
                [nameof(PrivateKeyPem)]
            );
    }

    private static string? TryGetPemError(string privateKeyPem)
    {
        try
        {
            // Normalize literal \n sequences produced by Azure App Service / environment variables
            // where a multi-line value is stored as the two-char sequence backslash+n.
            using var rsa = RSA.Create();
            rsa.ImportFromPem(privateKeyPem.Replace("\\n", "\n").AsSpan());
            return null;
        }
        catch (CryptographicException ex)
        {
            return ex.Message;
        }
    }
}
