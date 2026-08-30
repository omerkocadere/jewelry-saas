using KuyumSmart.Application.Common.Interfaces.Storage;
using KuyumSmart.Infrastructure.Configuration;

namespace KuyumSmart.Infrastructure.Services.Storage;

/// <summary>
/// Confines every <b>mutation</b> to this environment's own storage namespace: an object may only be written,
/// copied onto, or deleted when its key sits under one of <see cref="S3Options.WritablePrefixes"/>. Reads pass
/// straight through.
/// </summary>
/// <remarks>
/// <para>
/// The hazard this closes is specific and was live: test and production share one bucket, and the test database
/// is periodically restored from production, so after every restore the test environment holds rows pointing at
/// production's objects. Deleting a product there — an ordinary thing to do while testing — hands
/// <c>DeleteProductImagesAsync</c> production's keys and destroys files production is still serving. Isolating
/// the prefixes fixes where <i>new</i> data lands; it does nothing about the inherited keys, which is why the
/// boundary has to be enforced on the operation rather than assumed from configuration.
/// </para>
/// <para>
/// Reads are deliberately unguarded, and that asymmetry is the point: a restored test database is <i>supposed</i>
/// to display production's photos, and reading an object harms nothing. Only writing and deleting can damage the
/// other environment, so only writing and deleting are confined. <see cref="CopyAsync"/> is guarded on its
/// destination alone, for the same reason — the source is a read.
/// </para>
/// <para>
/// This is defence in depth, not the primary boundary: bucket policy or per-environment IAM credentials belong
/// in front of it, and would make the storage provider itself refuse the same calls. Until those exist this is
/// the only thing standing between a routine test-environment delete and production data loss, and it is worth
/// having even afterwards — it fails loudly, in our own logs, naming the offending key.
/// </para>
/// <para>
/// Failure model follows the port's own split (see <see cref="IObjectStorage"/>): the single-object operations
/// throw, because a caller asking to write outside its namespace is a programming or configuration fault with no
/// sensible partial outcome; <see cref="DeleteManyAsync"/> reports blocked keys as <b>data</b> in
/// <see cref="ObjectBatchDeleteResult.Failed"/> and still deletes the keys it may, because per-object failure is
/// already normal there and callers (product image cleanup, AI Studio job cleanup) treat it as such.
/// </para>
/// </remarks>
public sealed partial class EnvironmentScopedObjectStorage(
    IObjectStorage inner,
    IOptions<AwsOptions> awsOptions,
    ILogger<EnvironmentScopedObjectStorage> logger
) : IObjectStorage
{
    /// <summary>The prefixes as configured, used only to say which ones a refusal was measured against.</summary>
    private readonly IReadOnlyList<string> _writablePrefixes = awsOptions.Value.S3.WritablePrefixes;

    /// <summary>
    /// The same prefixes with the trailing slash already attached, built once.
    /// <para>
    /// The slash is what stops <c>product-images</c> from claiming <c>product-images-test/…</c> — precisely the
    /// neighbouring namespace this guard exists to keep out of reach. It is attached here rather than inside
    /// the check because it is a process constant: <see cref="DeleteManyAsync"/> measures every key in a
    /// product's gallery against every prefix, and interpolating there rebuilt the same handful of strings on
    /// every one of them.
    /// </para>
    /// </summary>
    private readonly string[] _scopePrefixes =
    [
        .. awsOptions.Value.S3.WritablePrefixes.Select(prefix => $"{prefix}/"),
    ];

    /// <summary>Provider error code reported for a key this environment may not delete. Not an S3 code — the
    /// request never reaches S3 — but it travels the same <see cref="ObjectDeleteError.Code"/> channel.</summary>
    private const string BlockedErrorCode = "EnvironmentScopeViolation";

    // ============================================================
    // Scope check
    // ============================================================

    /// <summary>
    /// A key is in scope when it sits under one of this environment's prefixes — see
    /// <see cref="_scopePrefixes"/> for why the trailing slash is load-bearing.
    /// </summary>
    private bool IsInScope(string key) =>
        _scopePrefixes.Any(prefix => key.StartsWith(prefix, StringComparison.Ordinal));

    private void EnsureInScope(string key, string operation)
    {
        if (IsInScope(key))
            return;

        LogBlocked(operation, key, string.Join(", ", _writablePrefixes));
        throw new ObjectStorageScopeViolationException(key, operation, _writablePrefixes);
    }

    // ============================================================
    // Guarded mutations
    // ============================================================

    public Task PutAsync(string key, Stream body, string contentType, CancellationToken cancellationToken)
    {
        EnsureInScope(key, nameof(PutAsync));
        return inner.PutAsync(key, body, contentType, cancellationToken);
    }

    /// <inheritdoc />
    /// <remarks>Only the destination is checked — copying <i>from</i> another environment's object is a read.</remarks>
    public Task CopyAsync(string sourceKey, string destinationKey, CancellationToken cancellationToken)
    {
        EnsureInScope(destinationKey, nameof(CopyAsync));
        return inner.CopyAsync(sourceKey, destinationKey, cancellationToken);
    }

    public Task DeleteAsync(string key, CancellationToken cancellationToken)
    {
        EnsureInScope(key, nameof(DeleteAsync));
        return inner.DeleteAsync(key, cancellationToken);
    }

    /// <inheritdoc />
    /// <remarks>
    /// Partial by design: out-of-scope keys come back in <see cref="ObjectBatchDeleteResult.Failed"/> while the
    /// in-scope ones are still deleted. A product whose gallery mixes inherited and locally-uploaded photos
    /// therefore cleans up its own files and leaves the other environment's alone, which is the correct outcome
    /// for both.
    /// </remarks>
    public async Task<ObjectBatchDeleteResult> DeleteManyAsync(
        IReadOnlyCollection<string> keys,
        CancellationToken cancellationToken
    )
    {
        var allowed = new List<string>(keys.Count);
        var blocked = new List<ObjectDeleteError>();

        foreach (var key in keys)
        {
            if (IsInScope(key))
                allowed.Add(key);
            else
                blocked.Add(
                    new ObjectDeleteError
                    {
                        Key = key,
                        Code = BlockedErrorCode,
                        Message =
                            $"Refused: '{key}' is outside this environment's writable prefixes "
                            + $"({string.Join(", ", _writablePrefixes)}).",
                    }
                );
        }

        if (blocked.Count > 0)
            LogBatchBlocked(blocked.Count, keys.Count, string.Join(", ", _writablePrefixes));

        // Skip the round trip when every key was refused — DeleteManyAsync already short-circuits an empty
        // collection, but saying so here keeps the blocked-only case an obvious no-op rather than an accident.
        if (allowed.Count == 0)
            return new ObjectBatchDeleteResult { Deleted = [], Failed = blocked };

        var result = await inner.DeleteManyAsync(allowed, cancellationToken);
        return blocked.Count == 0
            ? result
            : new ObjectBatchDeleteResult { Deleted = result.Deleted, Failed = [.. result.Failed, .. blocked] };
    }

    // ============================================================
    // Unguarded reads
    // ============================================================

    public Task<Stream> GetAsync(string key, CancellationToken cancellationToken) =>
        inner.GetAsync(key, cancellationToken);

    public string GetPresignedGetUrl(string key, TimeSpan ttl) => inner.GetPresignedGetUrl(key, ttl);

    // ============================================================
    // Logging
    // ============================================================

    [LoggerMessage(
        LogLevel.Error,
        "Storage {Operation} refused: key '{Key}' is outside this environment's writable prefixes ({Prefixes})."
    )]
    private partial void LogBlocked(string operation, string key, string prefixes);

    [LoggerMessage(
        LogLevel.Warning,
        "Storage batch delete refused {BlockedCount} of {TotalCount} keys: outside this environment's writable prefixes ({Prefixes}). The remaining keys were deleted."
    )]
    private partial void LogBatchBlocked(int blockedCount, int totalCount, string prefixes);
}

/// <summary>
/// Thrown when a single-object write, copy or delete targets a key outside this environment's storage
/// namespace. Carries the key and the allowed prefixes so the log entry alone explains the refusal.
/// </summary>
public sealed class ObjectStorageScopeViolationException(
    string key,
    string operation,
    IReadOnlyList<string> writablePrefixes
) : InvalidOperationException(
    $"Storage {operation} refused: key '{key}' is outside this environment's writable prefixes "
        + $"({string.Join(", ", writablePrefixes)})."
)
{
    public string Key { get; } = key;
    public string Operation { get; } = operation;
    public IReadOnlyList<string> WritablePrefixes { get; } = writablePrefixes;
}
