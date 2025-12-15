namespace KuyumSmart.Infrastructure.Configuration;

/// <summary>
/// AWS configuration options for S3 and other AWS services.
/// Bound from appsettings.json "AWS" section via IOptions pattern.
/// </summary>
/// <remarks>
/// <para><strong>Configuration Example:</strong></para>
/// <code>
/// {
///   "AWS": {
///     "Region": "eu-central-1",
///     "S3": {
///       "BucketName": "kuyumsmart-images"
///     }
///   }
/// }
/// </code>
///
/// <para><strong>Security Note:</strong></para>
/// Do not store AWS credentials in appsettings.json. Use one of the following methods:
/// <list type="bullet">
///   <item><description>IAM roles (EC2, ECS, Lambda)</description></item>
///   <item><description>AWS credentials file (~/.aws/credentials)</description></item>
///   <item><description>Environment variables (AWS_ACCESS_KEY_ID, AWS_SECRET_ACCESS_KEY)</description></item>
///   <item><description>User secrets (local development): dotnet user-secrets set "AWS:AccessKeyId" "..."</description></item>
/// </list>
/// </remarks>
public class AwsOptions
{
    /// <summary>
    /// AWS section name for configuration binding.
    /// </summary>
    public const string SectionName = "AWS";

    /// <summary>
    /// AWS region (e.g., "eu-central-1", "us-east-1").
    /// </summary>
    public required string Region { get; init; }

    /// <summary>
    /// S3-specific configuration options.
    /// </summary>
    public S3Options? S3 { get; init; }
}

/// <summary>
/// S3-specific configuration options.
/// </summary>
public class S3Options
{
    /// <summary>
    /// S3 bucket name for image storage.
    /// </summary>
    public required string BucketName { get; init; }
}
