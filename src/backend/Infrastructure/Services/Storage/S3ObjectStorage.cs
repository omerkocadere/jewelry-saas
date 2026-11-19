using Amazon.S3;
using Amazon.S3.Model;
using KuyumSmart.Application.Common.Telemetry;
using KuyumSmart.Infrastructure.Configuration;

namespace KuyumSmart.Infrastructure.Services.Storage;

/// <summary>
/// AWS S3 implementation of <see cref="IObjectStorage"/>: the one place in the codebase that talks to the
/// S3 SDK for object put/get/delete/presign. Cloudflare R2 is S3-API compatible, so an R2 migration only
/// needs this adapter pointed at the R2 endpoint (or a sibling adapter) — every caller stays untouched.
/// A thin pass-through: SDK exceptions surface unchanged (the calling domain services are the Result
/// boundary that catch, log, and map them); only the mechanical concerns — stream rewind, ContentLength
/// pre-sizing, and the 1000-object delete chunking — live here so they are not duplicated per service.
/// The one exception it absorbs is <see cref="DeleteObjectsException"/>, which carries a batch delete's
/// per-key outcome that <see cref="IObjectStorage.DeleteManyAsync"/> returns as data.
/// </summary>
public sealed class S3ObjectStorage(IAmazonS3 s3Client, IOptions<AwsOptions> awsOptions) : IObjectStorage
{
    private readonly string _bucket = awsOptions.Value.S3.BucketName;

    // ============================================================
    // Fields & constants
    // ============================================================

    /// <summary>
    /// AWS DeleteObjects hard limit: 1000 objects per request. <see cref="DeleteManyAsync"/> chunks to this.
    /// </summary>
    private const int MaxObjectsPerDeleteRequest = 1000;

    // ============================================================
    // Write & delete
    // ============================================================

    /// <inheritdoc />
    public async Task PutAsync(string key, Stream body, string contentType, CancellationToken cancellationToken)
    {
        // Rewind defensively: the body may come from an external producer (e.g. the AI provider stream) that
        // left the position mid-stream. Freshly-encoded streams are already at 0, so this is a no-op there.
        body.Position = 0;
        await s3Client.PutObjectAsync(
            new PutObjectRequest
            {
                BucketName = _bucket,
                Key = key,
                InputStream = body,
                ContentType = contentType,
            },
            cancellationToken
        );
    }

    /// <inheritdoc />
    public async Task CopyAsync(string sourceKey, string destinationKey, CancellationToken cancellationToken) =>
        // Server-side copy: S3 duplicates the object inside the bucket (content type + metadata preserved);
        // nothing is downloaded or uploaded through this process.
        await s3Client.CopyObjectAsync(
            new CopyObjectRequest
            {
                SourceBucket = _bucket,
                SourceKey = sourceKey,
                DestinationBucket = _bucket,
                DestinationKey = destinationKey,
            },
            cancellationToken
        );

    /// <inheritdoc />
    public async Task DeleteAsync(string key, CancellationToken cancellationToken) =>
        // S3 DeleteObject is idempotent — deleting a missing key succeeds, so this is safe to retry.
        await s3Client.DeleteObjectAsync(_bucket, key, cancellationToken);

    /// <inheritdoc />
    public async Task<ObjectBatchDeleteResult> DeleteManyAsync(
        IReadOnlyCollection<string> keys,
        CancellationToken cancellationToken
    )
    {
        if (keys.Count == 0)
            return new ObjectBatchDeleteResult { Deleted = [], Failed = [] };

        var deleted = new List<string>(keys.Count);
        var failed = new List<ObjectDeleteError>();

        // Chunk to the 1000-object per-request limit.
        foreach (var chunk in keys.Chunk(MaxObjectsPerDeleteRequest))
        {
            var response = await DeleteChunkAsync(chunk, cancellationToken);

            // SDK 4 leaves an absent list null, not empty: a chunk with every key refused has no DeletedObjects.
            deleted.AddRange((response.DeletedObjects ?? []).Select(d => d.Key));
            failed.AddRange(
                (response.DeleteErrors ?? []).Select(e => new ObjectDeleteError
                {
                    Key = e.Key,
                    Code = e.Code,
                    Message = e.Message,
                })
            );
        }

        // Single choke point for every batch delete (product images, AI Studio assets) — count failed deletes
        // (cost-only orphaned objects) here so observability never depends on each caller remembering to.
        if (failed.Count != 0)
            KuyumSmartTelemetry.Metrics.StorageDeletionsFailed.Add(failed.Count);

        return new ObjectBatchDeleteResult { Deleted = deleted, Failed = failed };
    }

    private async Task<DeleteObjectsResponse> DeleteChunkAsync(string[] chunk, CancellationToken cancellationToken)
    {
        try
        {
            return await s3Client.DeleteObjectsAsync(
                new DeleteObjectsRequest
                {
                    BucketName = _bucket,
                    Objects = [.. chunk.Select(k => new KeyVersion { Key = k })],
                    Quiet = false, // return both deleted and error objects so callers can reconcile
                },
                cancellationToken
            );
        }
        catch (DeleteObjectsException exception)
        {
            // The store answered 200 but refused some keys: the SDK raises that as this exception instead of
            // returning the response, so the refused keys are read from the response it carries. A failure of
            // the whole request is a different exception and still propagates.
            return exception.Response;
        }
    }

    // ============================================================
    // Read
    // ============================================================

    /// <inheritdoc />
    public async Task<Stream> GetAsync(string key, CancellationToken cancellationToken)
    {
        using var response = await s3Client.GetObjectAsync(_bucket, key, cancellationToken);
        // Pre-size with ContentLength so the MemoryStream doesn't double-allocate through 256→512→…→N.
        // S3 always provides a valid ContentLength for stored objects; clamp to int range (stored assets are
        // never near 2 GB, but casting without a check trips CA1806 on some analyzers).
        var capacity = response.ContentLength is > 0 and <= int.MaxValue ? (int)response.ContentLength : 0;
        var ms = new MemoryStream(capacity);
        await response.ResponseStream.CopyToAsync(ms, cancellationToken);
        ms.Position = 0;
        return ms;
    }

    // ============================================================
    // URL generation
    // ============================================================

    /// <inheritdoc />
    public string GetPresignedGetUrl(string key, TimeSpan ttl) =>
        s3Client.GetPreSignedURL(
            new GetPreSignedUrlRequest
            {
                BucketName = _bucket,
                Key = key,
                Expires = DateTime.UtcNow.Add(ttl),
                Verb = HttpVerb.GET,
            }
        );
}
