namespace KuyumSmart.Application.Common.Interfaces.AiStudio;

/// <summary>
/// Stores and serves AI Studio assets (uploaded sources and generated variations) in S3, and builds their
/// public delivery URLs (CloudFront signed when configured, else direct S3). Owns the full asset lifecycle:
/// validate + normalize + encode on the way in, raw/resized fetch on the way out, delete, and URL building.
/// </summary>
public interface IAiStudioAssetService
{
    /// <summary>
    /// Validates, normalizes (EXIF strip), downscales to fit the shared source dimension (longest side),
    /// re-encodes the source as WebP and stores it. Returns its S3 key.
    /// </summary>
    Task<Result<string>> UploadSourceAsync(int tenantId, int jobId, Stream source, CancellationToken cancellationToken);

    /// <summary>
    /// Makes an ALREADY-STORED object the job's source via a server-side storage copy — no download, no
    /// pixel decode, no second lossy re-encode. For trusted platform-ingested objects only (e.g. a product
    /// photo's stored source, which already passed the shared validate→normalize→encode standard); untrusted
    /// client bytes go through <see cref="UploadSourceAsync"/>. Returns the job source's S3 key.
    /// </summary>
    Task<Result<string>> CopySourceAsync(
        int tenantId,
        int jobId,
        string fromObjectKey,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Copies a finished variation into the PLATFORM-owned inspiration prefix via a server-side storage copy —
    /// byte-exact, no decode, no second lossy generation (identical rationale to <see cref="CopySourceAsync"/>).
    /// <para>The copy is what lets a curated inspiration outlive the source asset's deletion, and the source
    /// tenant's. The key is freshly versioned per promotion, so a re-promotion can never be served stale from a
    /// CDN cache. Returns the new object key; the caller owns the row that points at it.</para>
    /// </summary>
    Task<Result<string>> CopyToInspirationAsync(string fromAssetKey, CancellationToken cancellationToken);

    /// <summary>Stores one variation WebP at the job's variation key (1-based number). Returns its S3 key.</summary>
    Task<Result<string>> UploadVariationAsync(
        int tenantId,
        int jobId,
        int variationNumber,
        Stream webp,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Validates, normalizes and re-encodes a creative direction's cover art as WebP (longest side capped at
    /// the display dimension, encoded at display quality — it's a prominent, hover-zoomed cover photo, not a
    /// tiny UI icon) and stores it under a fresh <em>versioned</em> key — a replacement never reuses the old
    /// URL, so CDN caches can never serve a stale image. Returns the new S3 key; the caller owns pointing the
    /// direction at it and disposing of the previous object.
    /// </summary>
    Task<Result<string>> UploadDirectionCoverAsync(string directionKey, Stream source, CancellationToken cancellationToken);

    /// <summary>
    /// Downloads a stored asset, optionally resized so its longest side fits within
    /// <paramref name="maxSize"/> px (aspect ratio preserved, re-encoded WebP). A null <paramref name="maxSize"/>
    /// returns the stored bytes untouched. Returns a seekable, caller-owned stream positioned at 0.
    /// </summary>
    Task<Result<Stream>> DownloadResizedAsync(string key, int? maxSize, CancellationToken cancellationToken);

    /// <summary>Deletes a stored object by key. Treated as success if the object is already absent.</summary>
    Task<Result> DeleteAsync(string key, CancellationToken cancellationToken);

    /// <summary>
    /// Best-effort removal of every object a job could have produced — its source plus all candidate variation
    /// keys (<c>0..variationCount-1</c>). Used by the failure path to avoid orphaning objects whose DB rows were
    /// never committed (e.g. a partial upload). Deletes by deterministic key (idempotent — absent keys count as
    /// deleted), so it does not need to know which variations actually made it to storage. Never throws: storage
    /// faults are logged and swallowed so they cannot block the failure write that calls this.
    /// </summary>
    Task DeleteJobAssetsAsync(int tenantId, int jobId, int variationCount, CancellationToken cancellationToken);

    /// <summary>Public URL for a stored asset key (signed CloudFront when configured, else direct S3).</summary>
    string GetAssetUrl(string assetKey);

    /// <summary>
    /// Returns a short-lived presigned S3 GET URL (15-minute TTL) for use by external services (fal.ai).
    /// Unlike <see cref="GetAssetUrl"/>, this bypasses CloudFront and always generates a presigned S3 URL
    /// so external callers can fetch private objects without needing our AWS credentials.
    /// </summary>
    string GetExternalDownloadUrl(string key);
}
