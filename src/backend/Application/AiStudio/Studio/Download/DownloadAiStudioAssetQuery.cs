using KuyumSmart.Application.AiStudio.Studio.Common;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Application.AiStudio.Studio.Download;

/// <summary>
/// Exports one library asset at the requested size (resize is free — 0 credits). Tenant-scoped: the global
/// filter ensures a tenant can only export its own assets. Returns the image bytes + download metadata; the
/// endpoint streams them as a file.
/// </summary>
public sealed record DownloadAiStudioAssetQuery(int AssetId, AiStudioExportFormat Format)
    : IQuery<AiStudioFileDownload>,
        ITenantScoped;

internal sealed class DownloadAiStudioAssetQueryHandler(IApplicationDbContext dbContext, IAiStudioAssetService assets)
    : IQueryHandler<DownloadAiStudioAssetQuery, AiStudioFileDownload>
{
    public async Task<Result<AiStudioFileDownload>> Handle(
        DownloadAiStudioAssetQuery request,
        CancellationToken cancellationToken
    )
    {
        var asset = await dbContext
            .AiStudioAssets.AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == request.AssetId, cancellationToken);

        if (asset is null)
            return Result.Failure<AiStudioFileDownload>(AiStudioErrors.AssetNotFound(request.AssetId));

        var maxSize = MaxSizeFor(request.Format);
        var download = await assets.DownloadResizedAsync(asset.AssetKey, maxSize, cancellationToken);
        if (download.IsFailure)
            return Result.Failure<AiStudioFileDownload>(download.Error);

        await using var stream = download.Value;
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken);

        var fileName =
            $"ai-studio-{asset.JobId}-v{asset.VariationNumber}-{request.Format.ToString().ToLowerInvariant()}.webp";

        return new AiStudioFileDownload(buffer.ToArray(), fileName, "image/webp");
    }

    /// <summary>
    /// Longest-side pixel bound per format; null = original (no resize). Exhaustive over the enum: the
    /// validator (<see cref="DownloadAiStudioAssetQueryValidator"/>) guarantees only defined members reach
    /// here, so the default arm is unreachable for valid input — it throws to surface a future export format
    /// that was added to the enum but not mapped here, instead of silently serving the full-size original.
    /// </summary>
    private static int? MaxSizeFor(AiStudioExportFormat format) =>
        format switch
        {
            AiStudioExportFormat.Original => null,
            AiStudioExportFormat.Web2048 => 2048,
            AiStudioExportFormat.Web1024 => 1024,
            AiStudioExportFormat.Social1080 => 1080,
            AiStudioExportFormat.Preview512 => 512,
            AiStudioExportFormat.Thumbnail256 => 256,
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unmapped AI Studio export format."),
        };
}
