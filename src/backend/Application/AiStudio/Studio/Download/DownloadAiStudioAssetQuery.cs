using KuyumSmart.Application.AiStudio.Studio.Common;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.AiStudio.Studio.Events;

namespace KuyumSmart.Application.AiStudio.Studio.Download;

/// <summary>
/// Exports one library asset as a full-resolution JPEG (free — 0 credits). Tenant-scoped: the global filter
/// ensures a tenant can only export its own assets. Returns the image bytes + download metadata; the endpoint
/// streams them as a file.
/// <para>JPEG rather than the stored WebP for one reason: the file leaves the product. Print shops, marketplace
/// upload validators and pre-2022 desktop editors still turn <c>.webp</c> away, and an image the jeweler cannot
/// open is worth nothing regardless of how well it rendered. The format itself is declared once, in
/// <see cref="AiStudioExport"/>.</para>
/// <para>ONE size, deliberately. This offered six (Original/2048/1024/1080/512/256), which measured the export in
/// units a developer thinks in rather than jobs a jeweler has — and every one of those jobs (an Instagram post, a
/// WhatsApp reply, a marketplace listing, the print shop) is served by the largest file we hold, because every one
/// of those destinations resizes on its own. On the Social tier the top four returned the identical file, and
/// nobody has ever needed a 256px download. The event log records no format, so no member of that ladder could be
/// defended from data either.</para>
/// <para>Also reachable by a SuperAdmin curating the inspiration gallery, who reads across shops
/// (<c>AcrossShops()</c>), so "their own assets" means any tenant's — which is the intent. Soft-deleted assets stay
/// out, as they do for a shop. See the analytics guard below for the one thing that has to change because of
/// it.</para>
/// </summary>
public sealed record DownloadAiStudioAssetQuery(int AssetId)
    : IQuery<AiStudioFileDownload>,
        ITenantScoped,
        IOpenToSuperAdmin;

internal sealed class DownloadAiStudioAssetQueryHandler(
    IApplicationDbContext dbContext,
    IAiStudioAssetService assets,
    AiStudioAssetEventNotifier eventNotifier,
    ICurrentUser currentUser
) : IQueryHandler<DownloadAiStudioAssetQuery, AiStudioFileDownload>
{
    public async Task<Result<AiStudioFileDownload>> Handle(
        DownloadAiStudioAssetQuery request,
        CancellationToken cancellationToken
    )
    {
        var asset = await (
            dbContext.DataScope.IsPlatform ? dbContext.AiStudioAssets.AcrossShops() : dbContext.AiStudioAssets
        )
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == request.AssetId, cancellationToken);

        if (asset is null)
            return Result.Failure<AiStudioFileDownload>(AiStudioErrors.AssetNotFound(request.AssetId));

        var download = await assets.ExportForDownloadAsync(asset.AssetKey, cancellationToken);
        if (download.IsFailure)
            return Result.Failure<AiStudioFileDownload>(download.Error);

        // Analytics fact from a QUERY handler — a deliberate exception to CQRS purity: the download IS the
        // signal ("took it to use it") and this streaming endpoint is its only observation point. Best-effort
        // via the notifier, so a stats hiccup can never fail the export.
        //
        // Only when the caller OWNS the image. The event is stamped with the asset's tenant id, so a SuperAdmin
        // browsing candidates for the inspiration gallery would otherwise write fake positive votes into that
        // tenant's like-rate — corrupting the very dashboard (/platform/ai-studio-stats) the playbook §8 treats as
        // the authority for validating creative decisions. Comparing tenant ids rather than negating IsSuperAdmin
        // is the right predicate: it is true for exactly the caller whose signal this is.
        if (currentUser.TenantId == asset.TenantId)
            await eventNotifier.NotifyAsync(asset, AiStudioAssetEventType.Downloaded);

        // Hand the stream straight to the endpoint — it's already a seekable, position-0 MemoryStream (the S3
        // fetch and the JPEG encode both buffer in memory). Do NOT dispose it here: ownership transfers to
        // Results.File, which disposes it after the response is written. Buffering it into a byte[] would just
        // hold the image in memory a second (and third) time for no benefit.
        // Name and media type both come from AiStudioExport, so this handler states the export format nowhere.
        return new AiStudioFileDownload(
            download.Value,
            AiStudioExport.FileNameFor(asset.Id),
            AiStudioExport.ContentType
        );
    }
}
