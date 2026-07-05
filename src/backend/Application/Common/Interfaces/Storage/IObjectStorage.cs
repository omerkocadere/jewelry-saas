namespace KuyumSmart.Application.Common.Interfaces.Storage;

/// <summary>
/// Provider-agnostic object (blob) storage port. The single seam every service uses to put/get/delete bytes
/// and mint presigned download URLs — it deliberately knows nothing about images, WebP variants, or key
/// schemes. Today it is backed by AWS S3 (<c>S3ObjectStorage</c>); because Cloudflare R2 is S3-API
/// compatible, a future migration swaps only the adapter (and the AWS-specific URL signer), not the callers.
/// </summary>
/// <remarks>
/// Failure model is chosen per operation rather than uniformly:
/// <list type="bullet">
/// <item>
/// Single-object I/O (<see cref="PutAsync"/>, <see cref="GetAsync"/>, <see cref="DeleteAsync"/>)
/// <b>throws</b> on a hard fault. The codebase's Result-first rule governs <i>business logic</i>; a storage
/// fault (network, auth, missing bucket) is an exceptional infrastructure condition that the underlying SDK
/// already throws for. The domain services consuming this port are the Result boundary — they catch and
/// translate faults into user-facing, localized domain errors (e.g. <c>ImageErrors</c>, <c>AiStudioErrors</c>)
/// and log the raw exception server-side. Returning <c>Result</c> here would only add a generic error every
/// caller immediately discards.
/// </item>
/// <item>
/// <see cref="DeleteManyAsync"/> returns its outcome as <b>data</b>: per-object success/failure is normal
/// (some keys delete, some do not), not an exception. Only a total request failure throws.
/// </item>
/// <item><see cref="GetPresignedGetUrl"/> is a pure local computation and simply returns the URL.</item>
/// </list>
/// </remarks>
public interface IObjectStorage
{
    /// <summary>
    /// Uploads <paramref name="body"/> under <paramref name="key"/> with the given <paramref name="contentType"/>.
    /// The stream is rewound to position 0 before upload, so callers never have to reset it (e.g. when the
    /// body came from an external producer that left the position mid-stream).
    /// </summary>
    /// <exception cref="System.Exception">Thrown on a hard storage fault (network, auth, missing bucket) — see the failure-model remarks on this interface.</exception>
    Task PutAsync(string key, Stream body, string contentType, CancellationToken cancellationToken);

    /// <summary>
    /// Downloads the object at <paramref name="key"/> into a seekable, caller-owned stream positioned at 0
    /// (pre-sized from the stored ContentLength to avoid MemoryStream regrowth).
    /// </summary>
    /// <exception cref="System.Exception">Thrown on a hard storage fault (network, auth, missing key/bucket) — see the failure-model remarks on this interface.</exception>
    Task<Stream> GetAsync(string key, CancellationToken cancellationToken);

    /// <summary>
    /// Copies the object at <paramref name="sourceKey"/> to <paramref name="destinationKey"/> entirely
    /// server-side (S3 CopyObject) — no bytes travel through the application. Content type and metadata are
    /// preserved. Use whenever an already-stored object must appear under a second key (e.g. a product photo
    /// becoming an AI Studio job source): a copy is byte-exact, so unlike a download→re-encode→upload round
    /// trip it costs no transfer, no CPU, and no lossy quality generation.
    /// </summary>
    /// <exception cref="System.Exception">Thrown on a hard storage fault (network, auth, missing source key/bucket) — see the failure-model remarks on this interface.</exception>
    Task CopyAsync(string sourceKey, string destinationKey, CancellationToken cancellationToken);

    /// <summary>Deletes a single object. Idempotent — deleting a missing key succeeds.</summary>
    /// <exception cref="System.Exception">Thrown on a hard storage fault (network, auth, missing bucket) — see the failure-model remarks on this interface. Callers that must react to failure catch and translate it (the Result boundary), e.g. <c>AiStudioAssetService.DeleteAsync</c>.</exception>
    Task DeleteAsync(string key, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes many objects by exact key, transparently chunking to stay within the provider's per-request
    /// object limit (S3/R2: 1000). Returns which keys were deleted and which individually failed; a total
    /// request failure (network/auth) throws.
    /// </summary>
    /// <exception cref="System.Exception">Thrown only on a total request failure. Per-object failures are returned in <see cref="ObjectBatchDeleteResult.Failed"/>, not thrown.</exception>
    Task<ObjectBatchDeleteResult> DeleteManyAsync(
        IReadOnlyCollection<string> keys,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Builds a short-lived presigned GET URL for <paramref name="key"/>, letting an external service fetch a
    /// private object without our credentials. <paramref name="ttl"/> is the validity window.
    /// </summary>
    string GetPresignedGetUrl(string key, TimeSpan ttl);
}

/// <summary>Outcome of a batch delete: the exact object keys removed and the ones that failed.</summary>
public sealed record ObjectBatchDeleteResult
{
    public required IReadOnlyList<string> Deleted { get; init; }
    public required IReadOnlyList<ObjectDeleteError> Failed { get; init; }
}

/// <summary>A single failed object delete within a batch.</summary>
public sealed record ObjectDeleteError
{
    /// <summary>The exact object key that failed to delete.</summary>
    public required string Key { get; init; }

    /// <summary>Provider error code (e.g. "AccessDenied", "InternalError").</summary>
    public required string Code { get; init; }

    public required string Message { get; init; }
}
