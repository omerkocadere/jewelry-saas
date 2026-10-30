using Hangfire;
using KuyumSmart.Application.Common.Interfaces.Tenancy;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Infrastructure.Services.Background;

/// <summary>The Hangfire job behind one AI Studio render: it opens the render's scope and runs it there.</summary>
/// <remarks>
/// <para>Holds nothing but the scope runner and its logger, so Hangfire's activation builds no render graph of its own:
/// the <see cref="AiStudioJobRunner"/> and everything it depends on are resolved in the render's scope, with its data
/// scope named.</para>
///
/// <para><b>Whose rows.</b> The queue carries the job's id alone, so the job's tenant is read off its row first — the
/// one read across tenants (<see cref="IDataScopeRunner.InPlatformAsync{T}"/>) — and the render then runs in that
/// tenant (<see cref="IDataScopeRunner.InTenantAsync(int, Func{IServiceProvider, Task})"/>): the job, its sources, the
/// charge and the delivered variations are read and written through the tenant filter set to it.</para>
///
/// <para><see cref="AutomaticRetryAttribute"/> is set to 0 attempts because credit charging is forward-only; an
/// interrupted job is detected by the runner's re-entrancy guard and failed cleanly with a refund. Enqueued by this
/// type, never an interface: Hangfire reads its filter attributes off the type it was handed, so on an interface that
/// attribute would never be seen — and a failed render would be retried ten times, charging nothing back the first
/// nine.</para>
/// </remarks>
[AutomaticRetry(Attempts = 0)]
public sealed partial class AiStudioRenderJob(IDataScopeRunner scopes, ILogger<AiStudioRenderJob> logger)
{
    /// <param name="jobId">The AI Studio job to render.</param>
    /// <param name="redelivered">True only when <see cref="AiStudioJobSweeper"/> re-queued this job because
    /// it believed the original delivery was lost.</param>
    /// <param name="cancellationToken">Hangfire's, cancelled when the server stops.</param>
    public async Task RunAsync(int jobId, bool redelivered, CancellationToken cancellationToken)
    {
        var tenant = await scopes.InPlatformAsync(services =>
            services
                .GetRequiredService<IApplicationDbContext>()
                .AiStudioJobs.AcrossTenants()
                .Where(j => j.Id == jobId)
                .Select(j => (int?)j.TenantId)
                .FirstOrDefaultAsync(cancellationToken)
        );
        if (tenant is not { } tenantId)
        {
            LogJobMissing(jobId);
            return;
        }

        await scopes.InTenantAsync(
            tenantId,
            services => services.GetRequiredService<AiStudioJobRunner>().RunAsync(jobId, redelivered, cancellationToken)
        );
    }

    [LoggerMessage(LogLevel.Warning, "AiStudioRenderJob: job {JobId} not found; nothing to render.")]
    private partial void LogJobMissing(int jobId);
}
