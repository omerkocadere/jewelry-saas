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
/// <para>
/// The two key prefixes below define this environment's <b>storage namespace</b>: everything it writes lives
/// under one of them, and — enforced by <c>EnvironmentScopedObjectStorage</c> — it may not modify or delete a
/// single object outside them. That boundary is the whole reason they are per-environment values, so read
/// their remarks before changing one.
/// </para>
/// </summary>
public class S3Options
{
    /// <summary>
    /// S3 bucket name for image storage. Shared by every environment; the prefixes below, not the bucket,
    /// are what separate them.
    /// </summary>
    [Required]
    public required string BucketName { get; init; }

    /// <summary>
    /// S3 key prefix for all product image uploads (<c>{prefix}/{tenantId}/{productId}/{guid}_{variant}.webp</c>).
    /// Allowed characters: letters, digits, hyphens. No leading or trailing slashes.
    /// <para>
    /// WARNING: changing this in a running environment migrates nothing. Stored keys are full paths, so images
    /// already uploaded stay readable; only new uploads move to the new prefix.
    /// </para>
    /// </summary>
    [Required]
    public required string ImageKeyPrefix { get; init; }

    /// <summary>
    /// S3 key prefix for every AI Studio object — tenant render output (<c>{prefix}/{tenantId}/{jobId}/…</c>),
    /// creative-direction cover art (<c>{prefix}/scenes/…</c>) and the curated inspiration gallery
    /// (<c>{prefix}/inspirations/…</c>). Same character rules as <see cref="ImageKeyPrefix"/>.
    /// <para>
    /// One prefix covers all three because the boundary being drawn is the environment, not the kind of asset.
    /// An earlier design kept the catalog shared across environments on the grounds that it is curated once and
    /// meant to look identical everywhere; that was wrong. A shared writable path is a channel through which
    /// one environment mutates another: replacing cover art deletes the object the other environment still
    /// points at, and art uploaded while testing appears instantly to paying tenants in production.
    /// </para>
    /// </summary>
    [Required]
    public required string AiStudioKeyPrefix { get; init; }

    /// <summary>
    /// Every prefix this environment is allowed to write to — the namespace enforced by
    /// <c>EnvironmentScopedObjectStorage</c>.
    /// <para>
    /// Listed by hand, and nothing verifies the list is complete — but omission fails closed, which is why that
    /// is acceptable. A third <c>…KeyPrefix</c> added above and forgotten here is simply unwritable: the guard
    /// refuses every key built from it and the first upload throws, naming the key. The dangerous direction —
    /// a prefix reachable for writing that this environment does not own — cannot be reached by forgetting
    /// something, only by adding it here deliberately.
    /// </para>
    /// </summary>
    public IReadOnlyList<string> WritablePrefixes => [ImageKeyPrefix, AiStudioKeyPrefix];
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
