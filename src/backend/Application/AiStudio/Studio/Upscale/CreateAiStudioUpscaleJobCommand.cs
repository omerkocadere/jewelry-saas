using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.AiStudio.Studio.Events;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.AiStudio.Studio.Upscale;

/// <summary>
/// Queues a Print/4K upscale job (playbook §6): one finished library asset → the SAME image pixel-upscaled
/// to a print-grade master (~4K long edge). Never a regeneration — a generative re-render could change the
/// approved image; a pixel upscale preserves it exactly ("beğenirse upscale"). Costs a flat
/// <see cref="AiStudioChannels.UpscaleCreditCost"/> credit regardless of the source's channel. Returns the
/// new job id; the client polls it like any render.
/// </summary>
/// <remarks>
/// Tenant-scoped: the global filter confines the asset lookup to the caller's tenant, and the endpoint
/// policy (CanManageStore) guarantees a tenant id. Upscaling an image that is itself a 4K master is
/// rejected — the pixels are already at the print target, so a second pass would charge for zero gain.
/// </remarks>
public sealed record CreateAiStudioUpscaleJobCommand(int SourceAssetId) : ICommand<int>, ITenantScoped, IRequiresModule
{
    // Explicit implementation: ModuleGateBehaviour metadata, not request data — kept off the record's own
    // public surface (and so off the JSON wire format/OpenAPI schema) the same way ICacheInvalidating does.
    TenantModules IRequiresModule.RequiredModule => TenantModules.AiStudio;
}

internal sealed class CreateAiStudioUpscaleJobCommandHandler(
    IApplicationDbContext dbContext,
    IAiStudioCreditService credits,
    IAiStudioJobQueue jobQueue,
    ICurrentUser currentUser,
    AiStudioAssetEventNotifier eventNotifier
) : ICommandHandler<CreateAiStudioUpscaleJobCommand, int>
{
    public async Task<Result<int>> Handle(CreateAiStudioUpscaleJobCommand request, CancellationToken cancellationToken)
    {
        var tenantId = currentUser.TenantId!.Value; // ITenantScoped + CanManageStore policy guarantee non-null

        // The AiStudio module gate ran in ModuleGateBehaviour before this handler was ever invoked. This
        // handler has NO storage side effects at all (the job's source IS the existing asset image), so
        // nothing ever needs compensation before the single save below.

        // Select projects the join's CreativeDirectionKey/JewelryType/Kind directly — one round-trip, no full Job fetch.
        var loaded = await dbContext
            .AiStudioAssets.AsNoTracking()
            .Where(a => a.Id == request.SourceAssetId)
            .Select(a => new
            {
                Asset = a,
                JobCreativeDirectionKey = a.Job!.CreativeDirectionKey,
                JobJewelryType = a.Job.JewelryType,
                JobKind = a.Job.Kind,
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (loaded is null)
            return Result.Failure<int>(AiStudioErrors.AssetNotFound(request.SourceAssetId));

        var source = loaded.Asset;

        // An already-upscaled master is at the print target; a second pass charges a credit for zero gain.
        if (loaded.JobKind == AiStudioJobKind.Upscale)
            return Result.Failure<int>(AiStudioErrors.AlreadyUpscaled);

        // Flat cost — the same constant the runner charges from, so the pre-check can never disagree.
        const decimal creditCost = AiStudioChannels.UpscaleCreditCost;
        var balanceCheck = await credits.EnsureSufficientBalanceAsync(tenantId, creditCost, cancellationToken);
        if (balanceCheck.IsFailure)
            return Result.Failure<int>(balanceCheck.Error);

        // Born Queued directly — the source image already exists in storage (it IS the asset being upscaled),
        // so the AwaitingSource guard phase of the upload path does not apply.
        var job = new AiStudioJob
        {
            TenantId = tenantId,
            Kind = AiStudioJobKind.Upscale,
            SourceAssetId = request.SourceAssetId,
            // The asset's stored image is the upscale input — referenced in place, never copied. If the asset
            // is deleted while this job waits, the render fails cleanly and refunds (rare, acceptable).
            SourceImageKey = source.AssetKey,
            CreativeDirectionKey = loaded.JobCreativeDirectionKey,
            Channel = source.Channel,
            JewelryType = loaded.JobJewelryType,
            VariationCount = 1,
        };

        dbContext.AiStudioJobs.Add(job);
        await dbContext.SaveChangesAsync(cancellationToken);

        // Enqueue only after the commit, so the (possibly remote) Hangfire worker always finds a persisted row.
        jobQueue.Enqueue(job.Id);

        // Post-commit analytics: paying a credit to print this image is a vote backed by money.
        await eventNotifier.NotifyAsync(source, AiStudioAssetEventType.Upscaled);
        return job.Id;
    }
}
