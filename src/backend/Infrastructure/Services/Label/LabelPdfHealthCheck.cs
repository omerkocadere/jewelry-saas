using KuyumSmart.Infrastructure.Services.Pdf;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace KuyumSmart.Infrastructure.Services.Label;

/// <summary>
/// Reports whether QuestPDF's native libraries load, so a deploy that lost them is visible on
/// <c>/healthz</c> right after the upload instead of when a jeweler first prints a label.
/// Returns <see cref="HealthCheckResult.Degraded"/> — not unhealthy — on failure: label PDFs are one
/// feature, and the API must keep serving everything else.
/// </summary>
public sealed class LabelPdfHealthCheck : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            QuestPdfRuntime.EnsureReady();
            return Task.FromResult(HealthCheckResult.Healthy("QuestPDF native libraries loaded."));
        }
        catch (Exception ex)
        {
            return Task.FromResult(
                HealthCheckResult.Degraded(
                    "QuestPDF native libraries failed to load; PDF labels are unavailable.",
                    exception: ex
                )
            );
        }
    }
}
