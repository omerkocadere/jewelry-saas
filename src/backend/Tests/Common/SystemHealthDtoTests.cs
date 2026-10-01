using KuyumSmart.Api.Endpoints.Admin;
using KuyumSmart.Api.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using AppStatus = KuyumSmart.Application.Common.Models.HealthStatus;
using CheckStatus = Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus;

namespace KuyumSmart.Tests.Common;

/// <summary>What the SuperAdmin dashboard is told about each health check — the one-word probes say none of it.</summary>
public class SystemHealthDtoTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 9, 30, 0, TimeSpan.Zero);

    [Fact]
    public void EachCheck_IsReported_WithWhatItFound_AndWhetherReadyzWaitsOnIt()
    {
        var report = new HealthReport(
            new Dictionary<string, HealthReportEntry>
            {
                ["database"] = new(
                    CheckStatus.Healthy,
                    null,
                    TimeSpan.FromMilliseconds(12.34),
                    null,
                    null,
                    [HealthCheckExtensions.ReadyTag]
                ),
                ["rate-feed"] = new(
                    CheckStatus.Degraded,
                    "Cannot read the rate table since 2026-10-01 02:31:35Z.",
                    TimeSpan.FromMilliseconds(0.2),
                    null,
                    null
                ),
                ["s3"] = new(
                    CheckStatus.Unhealthy,
                    null,
                    TimeSpan.FromMilliseconds(30),
                    new TimeoutException("S3 timed out"),
                    null,
                    [HealthCheckExtensions.ReadyTag]
                ),
            },
            TimeSpan.FromMilliseconds(42.56)
        );

        var health = SystemHealthDto.From(report, Now);

        Assert.Equal((AppStatus.Unhealthy, Now, 42.6), (health.Status, health.CheckedAt, health.DurationMs));
        HealthCheckDto[] expected =
        [
            new("database", AppStatus.Healthy, null, 12.3, true),
            new("rate-feed", AppStatus.Degraded, "Cannot read the rate table since 2026-10-01 02:31:35Z.", 0.2, false),
            // A check that threw wrote no description of its own; its exception's message stands in.
            new("s3", AppStatus.Unhealthy, "S3 timed out", 30, true),
        ];
        Assert.Equal(expected, health.Checks);
    }
}
