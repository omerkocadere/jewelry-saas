using KuyumSmart.Domain.AiStudio.Studio.Presets;

namespace KuyumSmart.Domain.AiStudio.Studio;

/// <summary>
/// A render request: one source image transformed into N stub variations. Status advances forward-only
/// through the guarded methods below; the background processor is the only caller that drives transitions.
/// </summary>
public sealed class AiStudioJob : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    /// <summary>S3 object key of the validated, normalized source image.</summary>
    public string SourceImageKey { get; set; } = string.Empty;

    /// <summary>The render style this job is rendered against (required). Validated at job creation.</summary>
    public int PresetId { get; set; }

    public AiStudioPreset? Preset { get; set; }

    /// <summary>
    /// The full positive prompt composed from the preset at render time. Stored for audit/debugging and
    /// consumed by the real provider (S5); the stub records it but renders deterministically. Null until
    /// the <see cref="AiStudioJobStatus.Rendering"/> step.
    /// </summary>
    public string? ComposedPrompt { get; set; }

    public AiStudioJobStatus Status { get; set; } = AiStudioJobStatus.Queued;

    /// <summary>Number of variations requested (1–4). Also the credit cost (1 credit each).</summary>
    public int VariationCount { get; set; }

    /// <summary>
    /// Denormalized display/audit copy of the credits consumed for this job; 0 until the
    /// <see cref="AiStudioJobStatus.Rendering"/> step. NOT authoritative for refunds — the credit ledger
    /// (<c>CreditTransaction</c>) is the single source of truth, since this field can lag the ledger if the
    /// charge commits but its job write does not. Refund logic reads the ledger, not this value.
    /// </summary>
    public int CreditsCharged { get; set; }

    /// <summary>Developer-facing reason set when the job ends <see cref="AiStudioJobStatus.Failed"/>.</summary>
    public string? FailureReason { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }

    public ICollection<AiStudioAsset> Assets { get; set; } = [];

    /// <summary>
    /// Promotes a freshly created job from <see cref="AiStudioJobStatus.AwaitingSource"/> to
    /// <see cref="AiStudioJobStatus.Queued"/> once its source image has been stored. Called by the create
    /// handler — the only writer before the processor takes over — so a keyless job is never made processable.
    /// </summary>
    public Result MarkQueued() => Transition(AiStudioJobStatus.AwaitingSource, AiStudioJobStatus.Queued);

    public Result StartValidating() => Transition(AiStudioJobStatus.Queued, AiStudioJobStatus.Validating);

    public Result StartBackgroundRemoval() =>
        Transition(AiStudioJobStatus.Validating, AiStudioJobStatus.RemovingBackground);

    /// <summary>Enters the rendering step and records the credits charged for it.</summary>
    public Result StartRendering(int creditsCharged)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(creditsCharged);

        var result = Transition(AiStudioJobStatus.RemovingBackground, AiStudioJobStatus.Rendering);
        if (result.IsSuccess)
            CreditsCharged = creditsCharged;
        return result;
    }

    public Result Complete(DateTimeOffset now)
    {
        var result = Transition(AiStudioJobStatus.Rendering, AiStudioJobStatus.Completed);
        if (result.IsSuccess)
            CompletedAt = now;
        return result;
    }

    /// <summary>Terminal failure from any non-terminal state. Idempotent guard: already-terminal jobs are rejected.</summary>
    public Result Fail(string reason, DateTimeOffset now)
    {
        if (Status is AiStudioJobStatus.Completed or AiStudioJobStatus.Failed)
            return Result.Failure(AiStudioErrors.InvalidStateTransition);

        Status = AiStudioJobStatus.Failed;
        FailureReason = reason;
        CompletedAt = now;
        return Result.Success();
    }

    private Result Transition(AiStudioJobStatus from, AiStudioJobStatus to)
    {
        if (Status != from)
            return Result.Failure(AiStudioErrors.InvalidStateTransition);

        Status = to;
        return Result.Success();
    }
}
