namespace KuyumSmart.Domain.Common;

/// <summary>
/// Tracks S3 images that failed to delete and need retry cleanup.
/// </summary>
/// <remarks>
/// <para>
/// <b>Purpose:</b> When S3 deletion fails (network timeout, throttling, AWS outage),
/// this entity queues the image for background job retry instead of leaving orphaned files.
/// </para>
/// <para>
/// <b>Lifecycle:</b>
/// 1. Delete operation fails → Record created with IsProcessed=false
/// 2. Background job retries → Updates RetryCount, LastRetryAt
/// 3. Success → IsProcessed=true (never deleted, kept for audit)
/// 4. Max retries exceeded → IsProcessed=false, manual intervention needed
/// </para>
/// <para>
/// <b>Why Not Soft Delete?</b>
/// Records are NEVER deleted. They serve as:
/// - Audit trail (why did deletion fail?)
/// - Analytics (S3 error patterns, AWS region issues)
/// - Debugging (which images fail most?)
/// </para>
/// </remarks>
public class OrphanedS3Image : BaseAuditableEntity<int>
{
    /// <summary>
    /// S3 object key (e.g., "products/123/abc123-image.jpg").
    /// </summary>
    public required string ImageKey { get; set; }

    /// <summary>
    /// Product ID that owned this image (for audit trail).
    /// </summary>
    public int ProductId { get; set; }

    /// <summary>
    /// AWS S3 error code (e.g., "RequestTimeout", "SlowDown", "AccessDenied").
    /// </summary>
    /// <remarks>
    /// Null if deletion hasn't been attempted yet (initial failure was caught before S3 call).
    /// </remarks>
    public string? ErrorCode { get; set; }

    /// <summary>
    /// Full error message from S3 SDK.
    /// </summary>
    public string? ErrorMessage { get; set; }

    /// <summary>
    /// Number of retry attempts by background job.
    /// </summary>
    /// <remarks>
    /// Max retries: 5. After that, manual intervention required.
    /// </remarks>
    public int RetryCount { get; set; }

    /// <summary>
    /// Last retry attempt timestamp (UTC).
    /// </summary>
    public DateTimeOffset? LastRetryAt { get; set; }

    /// <summary>
    /// Whether background job successfully deleted this image from S3.
    /// </summary>
    /// <remarks>
    /// <para>
    /// true = Successfully deleted, no further action needed.
    /// false = Still orphaned, needs retry or manual cleanup.
    /// </para>
    /// <para>
    /// <b>INDEX:</b> Filtered index on (IsProcessed = false) for fast background job queries.
    /// </para>
    /// </remarks>
    public bool IsProcessed { get; set; }
}
