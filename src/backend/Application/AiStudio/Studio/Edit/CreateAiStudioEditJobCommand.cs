using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.AiStudio.Studio.Events;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.AiStudio.Studio.Edit;

/// <summary>
/// Queues an iterate-edit job ("Düzenle", playbook §5.7): one finished library asset + ONE free-text
/// instruction → a single edited variation. Costs exactly one variation's credits on the SOURCE asset's
/// channel — the channel (and with it aspect ratio, quality tier and model) is inherited, never asked again:
/// an edit must not change the image's shape. Returns the new job id; the client polls it like any render.
/// </summary>
/// <remarks>
/// Deliberately ONE instruction per job (the anti-drift contract, Google's clean-restart pattern): a
/// follow-up change is a new edit job created from the edited result, so instructions never accumulate
/// into an identity-eroding chain. Tenant-scoped: the global filter confines the asset lookup to the
/// caller's tenant, and the endpoint policy (CanManageStore) guarantees a tenant id.
/// </remarks>
public sealed record CreateAiStudioEditJobCommand(int SourceAssetId, string Instruction)
    : ICommand<int>,
        ITenantScoped,
        IRequiresModule
{
    // Explicit implementation: ModuleGateBehaviour metadata, not request data — kept off the record's own
    // public surface (and so off the JSON wire format/OpenAPI schema) the same way ICacheInvalidating does.
    TenantModules IRequiresModule.RequiredModule => TenantModules.AiStudio;
}

internal sealed class CreateAiStudioEditJobCommandHandler(
    IApplicationDbContext dbContext,
    IAiStudioCreditService credits,
    IAiStudioJobQueue jobQueue,
    ICurrentUser currentUser,
    AiStudioAssetEventNotifier eventNotifier
) : ICommandHandler<CreateAiStudioEditJobCommand, int>
{
    public async Task<Result<int>> Handle(CreateAiStudioEditJobCommand request, CancellationToken cancellationToken)
    {
        var tenantId = currentUser.TenantId!.Value; // ITenantScoped + CanManageStore policy guarantee non-null

        // The AiStudio module gate ran in ModuleGateBehaviour before this handler was ever invoked. This
        // handler has NO storage side effects at all (the job's source IS the existing asset image), so
        // nothing ever needs compensation before the single save below.

        // Select projects the join's CreativeDirectionKey/JewelryType directly — one round-trip, no full Job fetch.
        var loaded = await dbContext
            .AiStudioAssets.AsNoTracking()
            .Where(a => a.Id == request.SourceAssetId)
            .Select(a => new
            {
                Asset = a,
                JobCreativeDirectionKey = a.Job!.CreativeDirectionKey,
                JobJewelryType = a.Job.JewelryType,
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (loaded is null)
            return Result.Failure<int>(AiStudioErrors.AssetNotFound(request.SourceAssetId));

        var source = loaded.Asset;

        // Cost = one variation on the inherited channel (Social=1.0, Premium=1.5) — the same table the runner
        // charges from, so the pre-check can never disagree with the charge.
        var creditCost = AiStudioChannels.CreditCost(source.Channel);
        var balanceCheck = await credits.EnsureSufficientBalanceAsync(tenantId, creditCost, cancellationToken);
        if (balanceCheck.IsFailure)
            return Result.Failure<int>(balanceCheck.Error);

        // Born Queued directly — the source image already exists in storage (it IS the asset being edited),
        // so the AwaitingSource guard phase of the upload path does not apply.
        var job = new AiStudioJob
        {
            TenantId = tenantId,
            Kind = AiStudioJobKind.Edit,
            SourceAssetId = request.SourceAssetId,
            // Stored as given (the validator guarantees non-blank, ≤500 chars) — whitespace-collapse happens
            // once, at render time (AiStudioJobRunner, via JewelryIdentityRules.NormalizeDirection), the same
            // place UserDirection is normalized. Doing it here too would just be redone downstream.
            EditInstruction = request.Instruction,
            // The asset's stored image is the edit input — referenced in place, never copied. If the asset is
            // deleted while this job waits, the render fails cleanly and refunds (rare, acceptable).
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

        // Post-commit analytics: "liked, but change one thing" — a weak-positive engagement signal.
        await eventNotifier.NotifyAsync(source, AiStudioAssetEventType.EditSourced);
        return job.Id;
    }
}
