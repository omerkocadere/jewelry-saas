using KuyumSmart.Application.Common.Services;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.AiStudio.Studio.Events;

namespace KuyumSmart.Application.AiStudio.Studio.ProductChanged;

/// <summary>
/// Records the jeweler's "the product came out wrong" signal for one rendered variation (spec §10) — an
/// analytics-only fact, NOT a free re-render. It lets us measure how often and where the engine breaks the
/// product so we can improve it; the jeweler re-generates at normal cost like anyone else (free re-render was
/// deliberately rejected as abuse-prone). Never mutates the asset: it appends one
/// <see cref="AiStudioAssetEventType.ProductChanged"/> row per call to the append-only event log. Repeat calls
/// are therefore NOT deduplicated here — a write-time existence check would still race, so the log stays dumb
/// and the read side owns the semantics: <c>GetAiStudioLikeStatsQuery</c> counts DISTINCT flagged assets, so a
/// double-click cannot inflate the break rate. Tenant-scoped — the global filter confines the lookup to the
/// caller's own assets.
/// </summary>
public sealed record RecordAiStudioAssetProductChangedCommand(int Id) : ICommand, ITenantScoped;

internal sealed class RecordAiStudioAssetProductChangedCommandHandler(
    IApplicationDbContext dbContext,
    AiStudioAssetEventNotifier eventNotifier
) : ICommandHandler<RecordAiStudioAssetProductChangedCommand>
{
    public async Task<Result> Handle(
        RecordAiStudioAssetProductChangedCommand request,
        CancellationToken cancellationToken
    )
    {
        var asset = await dbContext.AiStudioAssets.FirstOrDefaultAsync(a => a.Id == request.Id, cancellationToken);
        if (asset is null)
            return Result.Failure(AiStudioErrors.AssetNotFound(request.Id));

        // Pure analytics — no mutation, no free render (spec §10). The notifier writes the event best-effort;
        // there's nothing else to commit here, so notify directly.
        await eventNotifier.NotifyAsync(asset, AiStudioAssetEventType.ProductChanged);
        return Result.Success();
    }
}
