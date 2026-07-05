using KuyumSmart.Domain.AiStudio.Studio.Scenes;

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

    /// <summary>The scene tile this job renders against (required). Validated at job creation.</summary>
    public int SceneFamilyId { get; set; }

    public SceneFamily? SceneFamily { get; set; }

    public AiStudioJobStatus Status { get; set; } = AiStudioJobStatus.Queued;

    /// <summary>Number of variations requested (1–4).</summary>
    public int VariationCount { get; set; }

    // --- Channel-aware generation inputs (shared across this job's variations) ---

    /// <summary>Where the output will be used. Drives aspect ratio, quality tier, and credit cost per
    /// variation (<see cref="AiStudioChannels"/>). Defaults to <see cref="AiStudioChannel.Square"/>.</summary>
    public AiStudioChannel Channel { get; set; } = AiStudioChannel.Square;

    /// <summary>Optional free-text creative direction the jeweler typed (e.g. "snowy backdrop, evening light").
    /// Folded into every variation's prompt by the scene composer; null when not provided.</summary>
    public string? UserDirection { get; set; }

    /// <summary>The jewelry product family, driving type-aware presentation and identity locks (playbook §5.2).
    /// <see cref="Studio.JewelryType.Unknown"/> (default) composes with type-neutral safe wording. Set from an
    /// optional user hint today; the product path (Category map) and VLM classification fill it in later phases.</summary>
    public JewelryType JewelryType { get; set; } = JewelryType.Unknown;

    /// <summary>Optional pinned composition role; null (default) lets the composer spread the channel-ranked
    /// roles across the set (playbook §5.3).</summary>
    public CompositionRole? PinnedRole { get; set; }

    /// <summary>Explore (default) draws a different concrete scene per variation; Consistent holds one drawn
    /// scene across the set and varies only the role (playbook §5.6).</summary>
    public VariationMode Mode { get; set; } = VariationMode.Explore;

    /// <summary>The light-mood axis, independent of the scene tile (playbook §5.5 axis 2). Must be one of the
    /// scene's <see cref="Scenes.SceneFamily.CompatibleLightModes"/> — enforced at job creation.</summary>
    public LightMode LightMode { get; set; } = LightMode.SoftStudio;

    /// <summary>When this job re-uses a previous variation's recipe ("generate in the style of that image"),
    /// the source asset id. Null for normal generations.</summary>
    public int? SourceRecipeAssetId { get; set; }

    // --- Asset-sourced kinds (Edit "Düzenle" / Upscale "Print/4K") ---

    /// <summary>What kind of work this job performs; see <see cref="AiStudioJobKind"/>. Defaults to Render.</summary>
    public AiStudioJobKind Kind { get; set; } = AiStudioJobKind.Render;

    /// <summary>Edit/Upscale jobs: the library asset being edited or upscaled. Its stored image IS this job's
    /// source (<see cref="SourceImageKey"/> points straight at the asset's key — no copy), and its
    /// channel/type/recipe are inherited. Plain reference (no FK), like <see cref="SourceRecipeAssetId"/> —
    /// deleting the asset later must not touch job history. Null for Render jobs.</summary>
    public int? SourceAssetId { get; set; }

    /// <summary>Edit jobs: the jeweler's single free-text instruction ("remove the flower"). Exactly ONE
    /// instruction per job — the anti-drift contract; a follow-up change is a new edit job from the result.
    /// Null for Render jobs.</summary>
    public string? EditInstruction { get; set; }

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
