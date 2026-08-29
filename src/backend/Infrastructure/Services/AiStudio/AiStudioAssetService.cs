using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Infrastructure.Configuration;
using KuyumSmart.Infrastructure.Services.Common;
using KuyumSmart.Infrastructure.Services.Images;
using SixLabors.ImageSharp;

namespace KuyumSmart.Infrastructure.Services.AiStudio;

/// <summary>
/// S3-backed asset service for AI Studio. Sources and direction cover art are validated + normalized +
/// re-encoded WebP on the way in; variations are stored as-is (already WebP from the provider). Asset URLs
/// are CloudFront signed URLs (via <see cref="ICloudFrontSigningService"/>) when a distribution is configured
/// — the production distribution is private (OAC) and rejects unsigned requests — otherwise direct
/// virtual-hosted-style S3. Source encode quality matches the product pipeline's source
/// (<see cref="WebpEncoding.SourceQuality"/>, Q90) — one standard for every master that is processed
/// further rather than merely displayed. Product Large sits a tier below at DisplayQuality; nothing here
/// does, because these assets are re-encoded downstream and quality lost once compounds.
/// <para>
/// Every key hangs off <see cref="S3Options.AiStudioKeyPrefix"/>, which is per-environment:
/// <c>{prefix}/{tenantId}/{jobId}/source.webp</c> and <c>{prefix}/{tenantId}/{jobId}/{index}.webp</c> for job
/// assets, <c>{prefix}/scenes/{directionKey}/{guidv7}.webp</c> for direction cover art, and
/// <c>{prefix}/inspirations/{guidv7}.webp</c> for the platform's own copies of curated gallery images. The
/// "scenes" segment predates the direction catalog and is left as-is — a storage-layout detail with no bearing
/// on image quality. Neither it nor <c>inspirations</c> can collide with a job key, whose first segment is
/// always a numeric tenant id.
/// </para>
/// <para>
/// Job keys are wholly deterministic — no GUID — and tenant and job ids come from each environment's own
/// identity sequence, so two environments sharing a prefix would collide by construction rather than by
/// accident; <see cref="DeleteJobAssetsAsync"/> compounds it by rebuilding the keys it deletes from
/// configuration rather than from the stored value. The per-environment prefix is what separates them, and
/// <c>EnvironmentScopedObjectStorage</c> enforces it on every mutation.
/// </para>
/// </summary>
public sealed partial class AiStudioAssetService(
    IObjectStorage storage,
    IOptions<AwsOptions> awsOptions,
    IOptions<ImageOptions> imageOptions,
    ICloudFrontSigningService urlSigner,
    ILogger<AiStudioAssetService> logger
) : IAiStudioAssetService
{
    // ============================================================
    // Fields & constants
    // ============================================================

    private readonly AwsOptions aws = awsOptions.Value;
    private readonly ImageOptions imageOptions = imageOptions.Value;

    /// <summary>External-download presigned URL TTL: ample for a render job, single-use from the caller's view.</summary>
    private static readonly TimeSpan ExternalDownloadTtl = TimeSpan.FromMinutes(15);

    private const string SourceFileName = "source.webp";
    private const string WebpContentType = "image/webp";

    /// <summary>Direction cover art longest-side cap: rendered as a prominent, hover-zoomed cover photo (SuperAdmin
    /// catalog grid + tenant-facing direction picker), not a tiny UI icon — 1280px stays crisp on retina
    /// grids with headroom for the picker's hover zoom. Its own tier, deliberately below the product Large
    /// display variant (1600px): cover art is chrome, never the thing a customer inspects.</summary>
    private const int CoverMaxDimension = 1280;

    // ============================================================
    // Key/path helpers
    // ============================================================

    private static string VariationFileName(int variationNumber) => $"{variationNumber}.webp";

    private string JobPrefix(int tenantId, int jobId) => $"{aws.S3.AiStudioKeyPrefix}/{tenantId}/{jobId}";

    // ============================================================
    // Upload
    // ============================================================

    // Cap at the shared source dimension (2048): the AI edit models output up to ~4 MP — a 2048px source
    // is ~3–4 MP depending on aspect ratio, right at the output ceiling. A larger source would be
    // re-downscaled by the model anyway (wasted upload/storage); a ~9 MP total input limit also applies.
    // EncodeResizedAsync never upscales, so a smaller source is stored at its own size.
    public Task<Result<string>> UploadSourceAsync(
        int tenantId,
        int jobId,
        Stream source,
        CancellationToken cancellationToken
    ) =>
        EncodeAndStoreAsync(
            $"{JobPrefix(tenantId, jobId)}/{SourceFileName}",
            source,
            WebpEncoding.SourceMaxDimension,
            WebpEncoding.SourceQuality,
            cancellationToken
        );

    public async Task<Result<string>> CopySourceAsync(
        int tenantId,
        int jobId,
        string fromObjectKey,
        CancellationToken cancellationToken
    )
    {
        // Server-side S3 copy — no bytes travel through the app server, no pixel decode, and crucially no
        // second lossy re-encode: the copied object already went through the full validate→normalize→encode
        // ingest at the shared 2048/Q90 standard when it entered the platform (product pipeline), so
        // re-running EncodeAndStoreAsync on it would only burn CPU and cost a quality generation.
        var key = $"{JobPrefix(tenantId, jobId)}/{SourceFileName}";
        try
        {
            await storage.CopyAsync(fromObjectKey, key, cancellationToken);
            return Result.Success(key);
        }
        catch (Exception ex) when (ResultBoundary.IsFault(ex, cancellationToken))
        {
            LogStorageFailed(ex, $"copy:{fromObjectKey}->{key}");
            return Result.Failure<string>(AiStudioErrors.StorageFailed($"copy:{key}"));
        }
    }

    public async Task<Result<string>> CopyToInspirationAsync(string fromAssetKey, CancellationToken cancellationToken)
    {
        // Same server-side copy, same reasoning as CopySourceAsync: the variation is already WebP at the
        // platform standard, so decoding and re-encoding it would only cost CPU and one lossy generation.
        //
        // A fresh versioned key per promotion (time-ordered v7 GUID, as UploadDirectionCoverAsync does) rather
        // than a key derived from the asset or the row id: re-promoting a de-listed image then cannot be served
        // stale from a CDN cache, and the copy can be made BEFORE the row exists — there is no id to wait for,
        // so the handler needs no insert-stub-then-update dance.
        var key = $"{aws.S3.AiStudioKeyPrefix}/inspirations/{Guid.CreateVersion7():N}.webp";
        try
        {
            await storage.CopyAsync(fromAssetKey, key, cancellationToken);
            return Result.Success(key);
        }
        catch (Exception ex) when (ResultBoundary.IsFault(ex, cancellationToken))
        {
            LogStorageFailed(ex, $"copy:{fromAssetKey}->{key}");
            return Result.Failure<string>(AiStudioErrors.StorageFailed($"copy:{key}"));
        }
    }

    public async Task<Result<string>> UploadVariationAsync(
        int tenantId,
        int jobId,
        int variationNumber,
        Stream webp,
        CancellationToken cancellationToken
    )
    {
        var key = $"{JobPrefix(tenantId, jobId)}/{VariationFileName(variationNumber)}";
        var put = await PutAsync(key, webp, cancellationToken);
        return put.IsSuccess ? Result.Success(key) : Result.Failure<string>(put.Error);
    }

    public Task<Result<string>> UploadDirectionCoverAsync(
        string directionKey,
        Stream source,
        CancellationToken cancellationToken
    ) =>
        // Versioned key (time-ordered v7 GUID): every upload lands on a fresh URL, so CloudFront can cache
        // cover art aggressively and still never serve a stale image after a replacement. The "scenes"
        // segment cannot collide with job keys — those are "{prefix}/{tenantId}/…" with a numeric tenant id.
        EncodeAndStoreAsync(
            $"{aws.S3.AiStudioKeyPrefix}/scenes/{directionKey}/{Guid.CreateVersion7():N}.webp",
            source,
            CoverMaxDimension,
            WebpEncoding.SourceQuality,
            cancellationToken
        );

    /// <summary>
    /// Shared validate→decode→normalize→encode→store pipeline behind every source-image upload
    /// (<see cref="UploadSourceAsync"/>, <see cref="UploadDirectionCoverAsync"/>) — only the target key and
    /// encode dimension/quality differ per caller.
    /// </summary>
    private async Task<Result<string>> EncodeAndStoreAsync(
        string key,
        Stream source,
        int maxDimension,
        int quality,
        CancellationToken cancellationToken
    )
    {
        try
        {
            // Shared ingest prelude (validate → decode → normalize) — one sequence with the product pipeline,
            // so the two ingestion paths can never drift in what they accept.
            var load = await ImageDecoder.LoadNormalizedAsync(source, imageOptions, cancellationToken);
            if (load.IsFailure)
                return Result.Failure<string>(load.Error);
            using var image = load.Value;

            using var ms = await WebpEncoding.EncodeResizedAsync(image, maxDimension, quality, cancellationToken);

            var put = await PutAsync(key, ms, cancellationToken);
            return put.IsSuccess ? Result.Success(key) : Result.Failure<string>(put.Error);
        }
        // Never swallow cancellation as a domain fault: the job runner re-queues on OperationCanceledException
        // but fails+refunds on a Result error, so masking a host shutdown as "processing failed" would wrongly
        // kill (and refund) an in-flight job instead of retrying it. Let cancellation propagate to that handler.
        catch (Exception ex) when (ResultBoundary.IsFault(ex, cancellationToken))
        {
            LogStorageFailed(ex, $"encode:{key}");
            return Result.Failure<string>(ImageErrors.ProcessingFailed);
        }
    }

    private async Task<Result> PutAsync(string key, Stream body, CancellationToken cancellationToken)
    {
        try
        {
            // PutAsync rewinds the body internally — the variation path feeds an external provider stream
            // whose position is not guaranteed (source/resize streams are already at 0, so it's a no-op there).
            await storage.PutAsync(key, body, WebpContentType, cancellationToken);
            return Result.Success();
        }
        catch (Exception ex) when (ResultBoundary.IsFault(ex, cancellationToken))
        {
            LogStorageFailed(ex, $"upload:{key}");
            return Result.Failure(AiStudioErrors.StorageFailed($"upload:{key}"));
        }
    }

    // ============================================================
    // Download
    // ============================================================

    public async Task<Result<Stream>> FetchAsync(string key, CancellationToken cancellationToken)
    {
        // This is the Result boundary for storage faults: catch the SDK exception, log it (full technical
        // detail, server-side) and surface a clean domain error that never leaks bucket names / ARNs.
        // Genuine caller-cancellation is excluded (ResultBoundary.IsFault) so it propagates for the runner to re-queue.
        try
        {
            var stream = await storage.GetAsync(key, cancellationToken);
            return Result.Success(stream);
        }
        catch (Exception ex) when (ResultBoundary.IsFault(ex, cancellationToken))
        {
            LogStorageFailed(ex, $"download:{key}");
            return Result.Failure<Stream>(AiStudioErrors.StorageFailed($"download:{key}"));
        }
    }

    // JpegEncoding is the concrete half of AiStudioExport.ContentType — change one and the other must follow.
    public async Task<Result<Stream>> ExportForDownloadAsync(string key, CancellationToken cancellationToken)
    {
        var download = await FetchAsync(key, cancellationToken);
        if (download.IsFailure)
            return download;

        // Always a re-encode, never a passthrough of the stored WebP: the point of an export is a file the
        // recipient can actually open, and that is exactly what the full-resolution master a jeweler takes to
        // a print shop has to be.
        await using var stored = download.Value;
        try
        {
            using var image = await Image.LoadAsync(ImageDecoder.DecodeOptions, stored, cancellationToken);
            var ms = await JpegEncoding.EncodeAsync(image, cancellationToken);
            return Result.Success<Stream>(ms);
        }
        catch (Exception ex) when (ResultBoundary.IsFault(ex, cancellationToken))
        {
            LogStorageFailed(ex, $"export:{key}");
            return Result.Failure<Stream>(AiStudioErrors.StorageFailed($"export:{key}"));
        }
    }

    // ============================================================
    // Delete
    // ============================================================

    public async Task<Result> DeleteAsync(string key, CancellationToken cancellationToken)
    {
        try
        {
            // Delete is idempotent — removing a missing key succeeds, so this is safe to retry.
            await storage.DeleteAsync(key, cancellationToken);
            return Result.Success();
        }
        catch (Exception ex) when (ResultBoundary.IsFault(ex, cancellationToken))
        {
            LogStorageFailed(ex, $"delete:{key}");
            return Result.Failure(AiStudioErrors.StorageFailed($"delete:{key}"));
        }
    }

    public async Task DeleteJobAssetsAsync(
        int tenantId,
        int jobId,
        int variationCount,
        CancellationToken cancellationToken
    )
    {
        var prefix = JobPrefix(tenantId, jobId);

        // Every object the job could have written: the source plus one key per requested variation. Listing the
        // bucket is unnecessary — keys are deterministic and DeleteManyAsync treats absent keys as deleted, so
        // enumerating candidates covers a partial upload without knowing which numbers actually landed.
        // Variations are numbered 1..N (see AiStudioAsset.VariationNumber), so candidate keys are 1.webp..N.webp.
        var keys = new List<string>(variationCount + 1) { $"{prefix}/{SourceFileName}" };
        for (var number = 1; number <= variationCount; number++)
            keys.Add($"{prefix}/{VariationFileName(number)}");

        try
        {
            var result = await storage.DeleteManyAsync(keys, cancellationToken);
            if (result.Failed.Count > 0)
                LogJobCleanupPartiallyFailed(jobId, result.Failed.Count, keys.Count);
        }
        catch (Exception ex)
        {
            // Best-effort: a failed cleanup must never propagate and block the job's failure write. The objects
            // become orphaned storage (cost only, no integrity risk); the StorageDeletionsFailed metric (emitted
            // in S3ObjectStorage.DeleteManyAsync) surfaces them.
            LogStorageFailed(ex, $"job-cleanup:{prefix}");
        }
    }

    // ============================================================
    // URL generation
    // ============================================================

    public string GetAssetUrl(string assetKey) =>
        // Signed CloudFront URL when a distribution is configured (the production distribution is private
        // and rejects unsigned requests), else direct S3. Delegated to the shared signer for one code path.
        urlSigner.GetSignedUrl(assetKey);

    public string? GetAssetUrlOrNull(string? assetKey) => string.IsNullOrEmpty(assetKey) ? null : GetAssetUrl(assetKey);

    public string GetExternalDownloadUrl(string key) =>
        // Presigned GET URL: accessible to external services (fal.ai) without our storage credentials.
        // The signed URL is single-use from the caller's perspective; TTL is ample for a render job.
        storage.GetPresignedGetUrl(key, ExternalDownloadTtl);

    // ============================================================
    // Logging
    // ============================================================

    [LoggerMessage(LogLevel.Error, "AI Studio asset operation failed for {What}")]
    private partial void LogStorageFailed(Exception exception, string what);

    [LoggerMessage(
        LogLevel.Warning,
        "AI Studio job {JobId} cleanup: {FailedCount}/{TotalCount} object(s) failed to delete; may be orphaned."
    )]
    private partial void LogJobCleanupPartiallyFailed(int jobId, int failedCount, int totalCount);
}
