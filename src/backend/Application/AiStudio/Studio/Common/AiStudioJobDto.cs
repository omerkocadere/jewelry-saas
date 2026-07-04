using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Application.AiStudio.Studio.Common;

/// <summary>Progress snapshot of a render job; the frontend polls this until the status is terminal.</summary>
public sealed record AiStudioJobDto
{
    public AiStudioJobStatus Status { get; init; }
    public string? FailureReason { get; init; }

    /// <summary>How many variations the job REQUESTED. A Completed job may deliver fewer (partial success —
    /// the failed slots were refunded per-variation); the frontend compares this against
    /// <see cref="Assets"/>.Count to show the "X/Y delivered, rest refunded" notice and a retry action.</summary>
    public int VariationCount { get; init; }

    public IReadOnlyList<AiStudioAssetDto> Assets { get; init; } = [];
}
