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
/// <param name="Channel">Where the output will be published — drives aspect ratio, quality tier, and the
/// per-variation credit cost (<see cref="AiStudioChannels"/>). A required, user-facing choice in both UX modes.</param>
public sealed record CreateAiStudioJobCommand(
    Stream Source,
    string FileName,
    int VariationCount,
    int PresetId,
    AiStudioChannel Channel
) : ICommand<int>, ITenantScoped
{
    /// <summary>Optional pinned camera framing; <see cref="AiStudioShotType.Auto"/> (default) lets the composer
    /// vary the framing across variations. Only surfaced in the advanced flow.</summary>
    public AiStudioShotType ShotType { get; init; } = AiStudioShotType.Auto;

    /// <summary>Optional free-text creative direction (advanced flow). Sanitized + folded into every variation's
    /// prompt by the composer. Null/blank when not provided.</summary>
    public string? UserDirection { get; init; }

    /// <summary>Sub-theme for the "Kampanya / Özel Gün" preset; ignored by the composer for other presets.
    /// Null falls back to <see cref="Domain.AiStudio.Studio.SeasonalTheme.GeneralGift"/> at compose time.</summary>
    public SeasonalTheme? SeasonalTheme { get; init; }

    /// <summary>"Generate in the style of this image": the library asset whose recipe (scene/lighting/surface/
    /// palette) is reproduced on the freshly uploaded product. When set, the preset is derived from that asset
    /// (<see cref="PresetId"/> is ignored) and the advanced levers above don't apply. Null for a normal render.</summary>
    public int? SourceRecipeAssetId { get; init; }
}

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

        // Gates — all fail fast, before we write anything to storage.
        if (!await IsAiStudioEnabledAsync(tenantId, cancellationToken))
            return Result.Failure<int>(AiStudioErrors.ModuleNotEnabled);

        var preset = await ResolvePresetAsync(request, cancellationToken);
        if (preset.IsFailure)
            return Result.Failure<int>(preset.Error);

        // Cost = variations × per-channel credit cost — the same formula the processor charges with, read from the
        // single AiStudioChannels source of truth. Checking here fails fast so we never store a source the tenant
        // can't pay to render (and a Premium job isn't under-checked against a Social cost).
        var creditCost = request.VariationCount * AiStudioChannels.CreditCost(request.Channel);
        var balance = await credits.GetBalanceAsync(tenantId, cancellationToken);
        if (balance.TotalCredits < creditCost)
            return Result.Failure<int>(CreditErrors.InsufficientBalance(creditCost, balance.TotalCredits));

        // Persist first to get the job id (the source S3 key embeds it). The job is born AwaitingSource — NOT
        // processable — so a crash before the source is stored can't leave a keyless Queued job for the processor.
        var job = NewJob(request, tenantId, preset.Value);
        dbContext.AiStudioJobs.Add(job);
        await dbContext.SaveChangesAsync(cancellationToken);

        // Store + validate + normalize the source. On failure, drop the empty job so no orphan row remains.
        var upload = await assets.UploadSourceAsync(tenantId, job.Id, request.Source, cancellationToken);
        if (upload.IsFailure)
        {
            dbContext.AiStudioJobs.Remove(job);
            await dbContext.SaveChangesAsync(cancellationToken);
            return Result.Failure<int>(upload.Error);
        }

        // Source is stored — record its key and promote to Queued so the job only becomes processable now.
        job.SourceImageKey = upload.Value;
        job.MarkQueued();
        await dbContext.SaveChangesAsync(cancellationToken);

        // Enqueue only after the commit above, so the (possibly remote) Hangfire worker always finds a fully
        // persisted, Queued row.
        jobQueue.Enqueue(job.Id);
        return job.Id;
    }

    /// <summary>AI Studio must be enabled on the tenant's effective plan modules.</summary>
    private async Task<bool> IsAiStudioEnabledAsync(int tenantId, CancellationToken cancellationToken)
    {
        var subscription = await dbContext
            .Subscriptions.AsNoTracking()
            .ForTenant(tenantId)
            .SingleOrDefaultAsync(cancellationToken);

        return subscription is not null && subscription.GetEffectiveModules().HasFlag(TenantModules.AiStudio);
    }

    /// <summary>
    /// Resolves the render preset id. Recipe-reuse ("generate in this style") takes it from the source asset's
    /// job — the live, delete-restricted <c>PresetId</c> FK — in a single indexed join, since the snapshotted Key
    /// exists for provenance, not lookup; that path works even if the preset was later deactivated (re-using an
    /// existing look, not the live catalog). A normal job validates the client-picked preset against the catalog.
    /// </summary>
    private async Task<Result<int>> ResolvePresetAsync(
        CreateAiStudioJobCommand request,
        CancellationToken cancellationToken
    )
    {
        if (request.SourceRecipeAssetId is int sourceAssetId)
        {
            // Tenant-scoped (global filter): a tenant can only reproduce its own renders. Null ⇒ no such asset.
            var presetId = await dbContext
                .AiStudioAssets.AsNoTracking()
                .Where(a => a.Id == sourceAssetId)
                .Select(a => (int?)a.Job!.PresetId)
                .SingleOrDefaultAsync(cancellationToken);
            if (presetId is null)
                return Result.Failure<int>(AiStudioErrors.AssetNotFound(sourceAssetId));
            return presetId.Value;
        }

        var preset = await dbContext
            .AiStudioPresets.AsNoTracking()
            .Where(p => p.Id == request.PresetId)
            .Select(p => new { p.Id, p.IsActive })
            .SingleOrDefaultAsync(cancellationToken);

        return preset switch
        {
            null => Result.Failure<int>(AiStudioErrors.PresetNotFound(request.PresetId)),
            { IsActive: false } => Result.Failure<int>(AiStudioErrors.PresetInactive),
            _ => preset.Id,
        };
    }

    private static AiStudioJob NewJob(CreateAiStudioJobCommand request, int tenantId, int presetId) =>
        new()
        {
            TenantId = tenantId,
            VariationCount = request.VariationCount,
            PresetId = presetId,
            // Channel-aware generation inputs, shared across this job's variations and consumed by the composer.
            Channel = request.Channel,
            ShotType = request.ShotType,
            // Blank free-text → null so the composer's sanitize path and the DB both see a clean absent value.
            UserDirection = string.IsNullOrWhiteSpace(request.UserDirection) ? null : request.UserDirection.Trim(),
            SeasonalTheme = request.SeasonalTheme,
            // Recipe-reuse: the runner loads this asset's recipe and reproduces its look on the new product.
            SourceRecipeAssetId = request.SourceRecipeAssetId,
            Status = AiStudioJobStatus.AwaitingSource,
        };
}
