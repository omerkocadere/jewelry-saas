using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Domain.AiStudio.Credits;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.AiStudio.Studio.Create;

/// <summary>
/// Queues an AI Studio render job for the current tenant: gates on the AiStudio module + credit balance,
/// stores the source image, and persists the job as <see cref="AiStudioJobStatus.Queued"/>. The background
/// processor performs the actual render. Returns the new job id.
/// </summary>
/// <remarks>
/// <paramref name="Source"/> must be a seekable stream (the endpoint passes the buffered upload stream
/// directly — see the CreateJob endpoint for why it is not copied into a MemoryStream).
/// Tenant-scoped: only store-management roles (TenantAdmin/StockOfficer) reach this (endpoint policy),
/// both of which always carry a tenant id, so it is guaranteed present.
/// </remarks>
public sealed record CreateAiStudioJobCommand(Stream Source, string FileName, int VariationCount, int PresetId)
    : ICommand<int>,
        ITenantScoped;

internal sealed class CreateAiStudioJobCommandHandler(
    IApplicationDbContext dbContext,
    IAiStudioAssetService assets,
    IAiStudioCreditService credits,
    IAiStudioJobQueue jobQueue,
    ICurrentUser currentUser
) : ICommandHandler<CreateAiStudioJobCommand, int>
{
    public async Task<Result<int>> Handle(CreateAiStudioJobCommand request, CancellationToken cancellationToken)
    {
        var tenantId = currentUser.TenantId!.Value; // ITenantScoped + CanManageStore policy guarantee non-null

        // 1. Module gate — AI Studio must be enabled on the tenant's effective plan modules.
        var subscription = await dbContext
            .Subscriptions.AsNoTracking()
            .ForTenant(tenantId)
            .SingleOrDefaultAsync(cancellationToken);

        if (subscription is null || !subscription.GetEffectiveModules().HasFlag(TenantModules.AiStudio))
            return Result.Failure<int>(AiStudioErrors.ModuleNotEnabled);

        // 2. Preset gate — must exist and still be selectable. Presets are a global catalog (not
        //    tenant-scoped), so a plain lookup is correct. Only IsActive is stored on the job (by id).
        var preset = await dbContext
            .AiStudioPresets.AsNoTracking()
            .Select(p => new { p.Id, p.IsActive })
            .SingleOrDefaultAsync(p => p.Id == request.PresetId, cancellationToken);

        if (preset is null)
            return Result.Failure<int>(AiStudioErrors.PresetNotFound(request.PresetId));
        if (!preset.IsActive)
            return Result.Failure<int>(AiStudioErrors.PresetInactive);

        // 3. Balance pre-check (1 credit per variation). The processor consumes for real at render start;
        //    this fails fast so we don't store a source the tenant can't pay to render.
        var balance = await credits.GetBalanceAsync(tenantId, cancellationToken);
        if (balance.TotalCredits < request.VariationCount)
            return Result.Failure<int>(CreditErrors.InsufficientBalance(request.VariationCount, balance.TotalCredits));

        // 4. Persist the job first to obtain its id (the source key embeds the job id). It starts in
        //    AwaitingSource — NOT processable — so a crash before the source is stored can never leave a
        //    keyless Queued job for the processor to choke on.
        var job = new AiStudioJob
        {
            TenantId = tenantId,
            VariationCount = request.VariationCount,
            PresetId = request.PresetId,
            Status = AiStudioJobStatus.AwaitingSource,
        };
        dbContext.AiStudioJobs.Add(job);
        await dbContext.SaveChangesAsync(cancellationToken);

        // 5. Upload + validate + normalize the source. On failure, remove the empty job (no orphan row).
        var upload = await assets.UploadSourceAsync(tenantId, job.Id, request.Source, cancellationToken);
        if (upload.IsFailure)
        {
            dbContext.AiStudioJobs.Remove(job);
            await dbContext.SaveChangesAsync(cancellationToken);
            return Result.Failure<int>(upload.Error);
        }

        // 6. Source is stored — record the key and promote to Queued in a single save so the job only
        //    becomes processable once it actually has a source.
        job.SourceImageKey = upload.Value;
        job.MarkQueued();
        await dbContext.SaveChangesAsync(cancellationToken);

        // 7. Enqueue for durable background rendering. Done only after the commit above, so the Hangfire worker
        //    (possibly on another instance) always finds a fully persisted, Queued row.
        jobQueue.Enqueue(job.Id);

        return job.Id;
    }
}
