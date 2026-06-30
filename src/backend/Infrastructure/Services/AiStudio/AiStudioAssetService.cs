using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Infrastructure.Configuration;
using KuyumSmart.Infrastructure.Services.Images;
using SixLabors.ImageSharp;

namespace KuyumSmart.Infrastructure.Services.AiStudio;

/// <summary>
/// S3-backed asset service for AI Studio. Sources are validated + normalized + re-encoded WebP on the way
/// in; variations are stored as-is (already WebP from the provider). Asset URLs are CloudFront signed URLs
/// (via <see cref="ICloudFrontSigningService"/>) when a distribution is configured — the production
/// distribution is private (OAC) and rejects unsigned requests — otherwise direct virtual-hosted-style S3.
/// Source encode quality matches the product pipeline (<see cref="WebpEncoding.SourceQuality"/>, Q90) so the
/// whole codebase has one image-quality standard. Keys: <c>{prefix}/{tenantId}/{jobId}/source.webp</c> and
/// <c>{prefix}/{tenantId}/{jobId}/{index}.webp</c>.
/// </summary>
public sealed partial class AiStudioAssetService(
    IObjectStorage storage,
    IOptions<AwsOptions> awsOptions,
    IOptions<ImageOptions> imageOptions,
    ICloudFrontSigningService urlSigner,
    ILogger<AiStudioAssetService> logger
) : IAiStudioAssetService
{
    private readonly AwsOptions aws = awsOptions.Value;
    private readonly ImageOptions imageOptions = imageOptions.Value;

    /// <summary>External-download presigned URL TTL: ample for a render job, single-use from the caller's view.</summary>
    private static readonly TimeSpan ExternalDownloadTtl = TimeSpan.FromMinutes(15);

    private const string SourceFileName = "source.webp";
    private const string WebpContentType = "image/webp";

    private static string VariationFileName(int variationNumber) => $"{variationNumber}.webp";

    private string JobPrefix(int tenantId, int jobId) => $"{aws.S3.AiStudioKeyPrefix}/{tenantId}/{jobId}";

    public async Task<Result<string>> UploadSourceAsync(
        int tenantId,
        int jobId,
        Stream source,
        CancellationToken cancellationToken
    )
    {
        try
        {
            var validationError = await ImageDecoder.ValidateAsync(source, imageOptions);
            if (validationError is not null)
                return Result.Failure<string>(validationError);

            using var image = await Image.LoadAsync(ImageDecoder.DecodeOptions, source, cancellationToken);
            ImageDecoder.NormalizeInPlace(image);

            // Cap at the shared source dimension (2048): the AI edit models output up to ~4 MP — a 2048px source
            // is ~3–4 MP depending on aspect ratio, right at the output ceiling. A larger source would be
            // re-downscaled by the model anyway (wasted upload/storage); a ~9 MP total input limit also applies.
            // EncodeResizedAsync never upscales, so a smaller source is stored at its own size.
            using var ms = await WebpEncoding.EncodeResizedAsync(
                image,
                WebpEncoding.SourceMaxDimension,
                WebpEncoding.SourceQuality,
                cancellationToken
            );

            var key = $"{JobPrefix(tenantId, jobId)}/{SourceFileName}";
            var put = await PutAsync(key, ms, cancellationToken);
            return put.IsSuccess ? Result.Success(key) : Result.Failure<string>(put.Error);
        }
        catch (Exception ex)
        {
            LogStorageFailed(ex, "source", jobId);
            return Result.Failure<string>(ImageErrors.ProcessingFailed);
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

    private async Task<Result<Stream>> DownloadAsync(string key, CancellationToken cancellationToken)
    {
        // This is the Result boundary for storage faults: catch the SDK exception, log it (full technical
        // detail, server-side) and surface a clean domain error that never leaks bucket names / ARNs.
        try
        {
            var stream = await storage.GetAsync(key, cancellationToken);
            return Result.Success(stream);
        }
        catch (Exception ex)
        {
            LogStorageFailed(ex, $"download:{key}", 0);
            return Result.Failure<Stream>(AiStudioErrors.StorageFailed($"download:{key}"));
        }
    }

    public async Task<Result<Stream>> DownloadResizedAsync(
        string key,
        int? maxSize,
        CancellationToken cancellationToken
    )
    {
        var download = await DownloadAsync(key, cancellationToken);
        if (download.IsFailure)
            return download;

        // Original: return the stored bytes untouched (no re-encode). Caller owns and must dispose the stream.
        if (maxSize is null or <= 0)
            return download;

        await using var stored = download.Value;
        try
        {
            using var image = await Image.LoadAsync(ImageDecoder.DecodeOptions, stored, cancellationToken);
            var ms = await WebpEncoding.EncodeResizedAsync(
                image,
                maxSize.Value,
                WebpEncoding.ResizedQuality,
                cancellationToken
            );
            return Result.Success<Stream>(ms);
        }
        catch (Exception ex)
        {
            LogStorageFailed(ex, $"resize:{key}", 0);
            return Result.Failure<Stream>(AiStudioErrors.StorageFailed($"resize:{key}"));
        }
    }

    public async Task<Result> DeleteAsync(string key, CancellationToken cancellationToken)
    {
        try
        {
            // Delete is idempotent — removing a missing key succeeds, so this is safe to retry.
            await storage.DeleteAsync(key, cancellationToken);
            return Result.Success();
        }
        catch (Exception ex)
        {
            LogStorageFailed(ex, $"delete:{key}", 0);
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
            LogStorageFailed(ex, $"job-cleanup:{prefix}", jobId);
        }
    }

    public string GetAssetUrl(string assetKey) =>
        // Signed CloudFront URL when a distribution is configured (the production distribution is private
        // and rejects unsigned requests), else direct S3. Delegated to the shared signer for one code path.
        urlSigner.GetSignedUrl(assetKey);

    public string GetExternalDownloadUrl(string key) =>
        // Presigned GET URL: accessible to external services (fal.ai) without our storage credentials.
        // The signed URL is single-use from the caller's perspective; TTL is ample for a render job.
        storage.GetPresignedGetUrl(key, ExternalDownloadTtl);

    private async Task<Result> PutAsync(string key, Stream body, CancellationToken cancellationToken)
    {
        try
        {
            // PutAsync rewinds the body internally — the variation path feeds an external provider stream
            // whose position is not guaranteed (source/resize streams are already at 0, so it's a no-op there).
            await storage.PutAsync(key, body, WebpContentType, cancellationToken);
            return Result.Success();
        }
        catch (Exception ex)
        {
            LogStorageFailed(ex, key, 0);
            return Result.Failure(AiStudioErrors.StorageFailed($"upload:{key}"));
        }
    }

    [LoggerMessage(LogLevel.Error, "AI Studio asset operation failed for {What} (job {JobId})")]
    private partial void LogStorageFailed(Exception exception, string what, int jobId);

    [LoggerMessage(
        LogLevel.Warning,
        "AI Studio job {JobId} cleanup: {FailedCount}/{TotalCount} object(s) failed to delete; may be orphaned."
    )]
    private partial void LogJobCleanupPartiallyFailed(int jobId, int failedCount, int totalCount);
}
