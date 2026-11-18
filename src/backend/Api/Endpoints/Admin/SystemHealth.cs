using KuyumSmart.Domain.Subscriptions;
using CheckStatus = Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus;
using HealthCheckService = Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckService;
using HealthReport = Microsoft.Extensions.Diagnostics.HealthChecks.HealthReport;

namespace KuyumSmart.Api.Endpoints.Admin;

/// <summary>
/// The platform's health check by check, for the SuperAdmin dashboard.
/// </summary>
public sealed class SystemHealth : IEndpointGroup
{
    /// <summary>The platform's own screens: a platform admin has no tenant and no plan.</summary>
    public static TenantModules RequiredModule => TenantModules.None;

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder.RequireAuthorization(SecurityExtensions.SuperAdminPolicy);

        groupBuilder.MapGet(GetSystemHealth).Produces<SystemHealthDto>(StatusCodes.Status200OK);
    }

    /// <summary>Run every health check and report each one</summary>
    /// <remarks>
    /// The checks behind /healthz, one by one: what each found, how long it took, and whether /readyz waits
    /// on it. They run on every request. Requires SuperAdmin.
    /// </remarks>
    internal static async Task<IResult> GetSystemHealth(
        HealthCheckService health,
        TimeProvider time,
        CancellationToken cancellationToken
    )
    {
        // The anonymous probes answer one word, as Microsoft's guidance asks of a public endpoint: a check's
        // description can name a bucket or carry an exception's message. The detail is here, for a person.
        var askedAt = time.GetUtcNow();
        var report = await health.CheckHealthAsync(cancellationToken);
        return Results.Ok(SystemHealthDto.From(report, askedAt));
    }
}

/// <summary>The platform's health: every check's answer, and when they were asked.</summary>
/// <param name="Status">The worst answer among the checks.</param>
/// <param name="CheckedAt">When the checks were asked for.</param>
/// <param name="DurationMs">How long the checks took together.</param>
/// <param name="Checks">Each check, in the order they were registered.</param>
public sealed record SystemHealthDto(
    HealthStatus Status,
    DateTimeOffset CheckedAt,
    double DurationMs,
    IReadOnlyList<HealthCheckDto> Checks
)
{
    internal static SystemHealthDto From(HealthReport report, DateTimeOffset checkedAt) =>
        new(
            ToStatus(report.Status),
            checkedAt,
            Milliseconds(report.TotalDuration),
            [
                .. report.Entries.Select(entry => new HealthCheckDto(
                    entry.Key,
                    ToStatus(entry.Value.Status),
                    // A thrown exception's message already is the description, and every check here writes its
                    // own; a check that hands back only an exception would show nothing without this.
                    entry.Value.Description
                        ?? entry.Value.Exception?.Message,
                    Milliseconds(entry.Value.Duration),
                    entry.Value.Tags.Contains(HealthCheckExtensions.ReadyTag)
                )),
            ]
        );

    private static HealthStatus ToStatus(CheckStatus status) =>
        status switch
        {
            CheckStatus.Healthy => HealthStatus.Healthy,
            CheckStatus.Degraded => HealthStatus.Degraded,
            _ => HealthStatus.Unhealthy,
        };

    private static double Milliseconds(TimeSpan duration) => Math.Round(duration.TotalMilliseconds, 1);
}

/// <summary>One health check's answer.</summary>
/// <param name="Name">The check's registered name: database, s3, label-pdf, rate-feed.</param>
/// <param name="Status">What it found.</param>
/// <param name="Description">What it found, in the check's own words; null when it had nothing to add.</param>
/// <param name="DurationMs">How long the check took.</param>
/// <param name="PartOfReadyz">Whether /readyz waits on it: a failure here takes the API out of rotation.</param>
public sealed record HealthCheckDto(
    string Name,
    HealthStatus Status,
    string? Description,
    double DurationMs,
    bool PartOfReadyz
);
