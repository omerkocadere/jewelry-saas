using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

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
}
