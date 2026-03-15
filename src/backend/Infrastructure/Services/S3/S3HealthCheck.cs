using Amazon.S3;
using Amazon.S3.Model;
using KuyumSmart.Infrastructure.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Infrastructure.Services.S3;

/// <summary>
/// Health check that verifies S3 bucket accessibility by sending a HEAD request
/// (<see cref="GetBucketLocationAsync"/>) to the configured bucket.
/// Returns <see cref="HealthCheckResult.Healthy"/> on success,
/// <see cref="HealthCheckResult.Unhealthy"/> on any S3 or network failure.
/// </summary>
public sealed class S3HealthCheck(IAmazonS3 s3Client, IOptions<AwsOptions> options) : IHealthCheck
{
    private readonly string _bucketName = options.Value.S3.BucketName;

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            GetBucketLocationResponse response = await s3Client.GetBucketLocationAsync(
                new GetBucketLocationRequest { BucketName = _bucketName },
                cancellationToken
            );

            return response.HttpStatusCode == System.Net.HttpStatusCode.OK
                ? HealthCheckResult.Healthy($"S3 bucket '{_bucketName}' is accessible.")
                : HealthCheckResult.Degraded(
                    $"S3 bucket '{_bucketName}' returned unexpected status {response.HttpStatusCode}."
                );
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy($"S3 bucket '{_bucketName}' is not accessible.", exception: ex);
        }
    }
}
