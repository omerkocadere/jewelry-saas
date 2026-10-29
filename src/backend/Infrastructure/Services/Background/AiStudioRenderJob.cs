using Hangfire;
using KuyumSmart.Application.Common.Interfaces.Tenancy;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Infrastructure.Services.Background;

/// <summary>The Hangfire job behind one AI Studio render: it opens the render's scope and runs it there.</summary>
/// <remarks>
/// <para>Holds nothing but the scope runner, so Hangfire's activation builds no render graph of its own: the
/// <see cref="AiStudioJobRunner"/> and everything it depends on are resolved in the render's scope, with its data
/// scope named.</para>
///
/// <para><see cref="AutomaticRetryAttribute"/> is set to 0 attempts because credit charging is forward-only; an
/// interrupted job is detected by the runner's re-entrancy guard and failed cleanly with a refund. Enqueued by this
/// type, never an interface: Hangfire reads its filter attributes off the type it was handed, so on an interface that
/// attribute would never be seen — and a failed render would be retried ten times, charging nothing back the first
/// nine.</para>
/// </remarks>
[AutomaticRetry(Attempts = 0)]
public sealed class AiStudioRenderJob(IDataScopeRunner scopes)
{
    /// <param name="jobId">The AI Studio job to render.</param>
    /// <param name="redelivered">True only when <see cref="AiStudioJobSweeper"/> re-queued this job because
    /// it believed the original delivery was lost.</param>
    /// <param name="cancellationToken">Hangfire's, cancelled when the server stops.</param>
    public Task RunAsync(int jobId, bool redelivered, CancellationToken cancellationToken) =>
        scopes.InPlatformAsync(services =>
            services.GetRequiredService<AiStudioJobRunner>().RunAsync(jobId, redelivered, cancellationToken)
        );
}
