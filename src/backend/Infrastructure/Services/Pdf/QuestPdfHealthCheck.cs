using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace KuyumSmart.Infrastructure.Services.Pdf;

/// <summary>
/// Reports whether QuestPDF's native libraries load and the typeface embedded in this assembly registers,
/// so a deploy that lost either is visible on <c>/healthz</c> right after the upload instead of when a
/// jeweler first prints a label.
/// Returns <see cref="HealthCheckResult.Degraded"/> — not unhealthy — on failure: PDFs are a few
/// features, and the API must keep serving everything else.
/// </summary>
public sealed class QuestPdfHealthCheck : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            QuestPdfRuntime.EnsureReady();
            return Task.FromResult(HealthCheckResult.Healthy("QuestPDF native libraries and typeface loaded."));
        }
        catch (Exception ex)
        {
            return Task.FromResult(
                HealthCheckResult.Degraded(
                    "QuestPDF native libraries or typeface failed to load; PDF labels and demo invoices are unavailable.",
                    exception: ex
                )
            );
        }
    }
}
