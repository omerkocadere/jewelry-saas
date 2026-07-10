using KuyumSmart.Domain.AiStudio.Studio.Scenes;

namespace KuyumSmart.Domain.AiStudio.Studio;

/// <summary>
/// A render request: one source image turned into N variations. Status only moves forward, through the
/// guarded methods below. Only the background processor calls them.
/// </summary>
public sealed class AiStudioJob : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    /// <summary>S3 key of the validated, normalized source image.</summary>
    public string SourceImageKey { get; set; } = string.Empty;

    /// <summary>The scene tile this job renders against. Required, checked when the job is created.</summary>
    public int SceneFamilyId { get; set; }

    public SceneFamily? SceneFamily { get; set; }

    public AiStudioJobStatus Status { get; set; } = AiStudioJobStatus.Queued;

    /// <summary>Number of variations requested (1–4).</summary>
    public int VariationCount { get; set; }

    // --- Channel-aware generation inputs (shared across this job's variations) ---

    /// <summary>Where the output will be used. Sets aspect ratio, quality tier, and credit cost per
    /// variation (<see cref="AiStudioChannels"/>). Defaults to <see cref="AiStudioChannel.Square"/>.</summary>
    public AiStudioChannel Channel { get; set; } = AiStudioChannel.Square;

    /// <summary>Optional free-text direction from the jeweler (e.g. "snowy backdrop, evening light").
    /// Added to every variation's prompt by the scene composer; null if not given.</summary>
    public string? UserDirection { get; set; }

    /// <summary>The jewelry type, used for type-aware presentation and identity locks (playbook §5.2).
    /// Defaults to <see cref="JewelryType.Unknown"/>, which uses safe, type-neutral wording. Set from
    /// an optional user hint for now; category mapping and VLM classification will fill it in later.</summary>
    public JewelryType JewelryType { get; set; } = JewelryType.Unknown;

    /// <summary>Optional pinned composition role. If null (default), the composer spreads the channel-ranked
    /// roles across the set (playbook §5.3).</summary>
    public CompositionRole? PinnedRole { get; set; }

    /// <summary>Explore (default) picks a different scene per variation; Consistent keeps one scene across
    /// the set and only varies the role (playbook §5.6).</summary>
    public VariationMode Mode { get; set; } = VariationMode.Explore;

    /// <summary>When this job reuses a previous variation's recipe ("generate in the style of that image"),
    /// this is the source asset id. Null for normal generations.</summary>
    public int? SourceRecipeAssetId { get; set; }

    // --- Asset-sourced kinds (Edit "Düzenle" / Upscale "Print/4K") ---

    /// <summary>What kind of work this job does; see <see cref="AiStudioJobKind"/>. Defaults to Render.</summary>
    public AiStudioJobKind Kind { get; set; } = AiStudioJobKind.Render;

    /// <summary>Edit/Upscale jobs: the library asset being edited or upscaled. Its stored image is this
    /// job's source directly (<see cref="SourceImageKey"/> points at the asset's key, no copy), and its
    /// channel/type/recipe are inherited. Plain reference, no FK, like <see cref="SourceRecipeAssetId"/> —
    /// deleting the asset later must not affect job history. Null for Render jobs.</summary>
    public int? SourceAssetId { get; set; }

    /// <summary>Edit jobs: the jeweler's one free-text instruction ("remove the flower"). Only one
    /// instruction per job; a follow-up change becomes a new edit job on the result. Null for Render jobs.</summary>
    public string? EditInstruction { get; set; }

    /// <summary>
    /// Copy of the credits spent on this job, for display/audit only; 0 until the
    /// <see cref="AiStudioJobStatus.Rendering"/> step. Not authoritative for refunds — the credit ledger
    /// (<c>CreditTransaction</c>) is the source of truth, since this field can fall behind it if the charge
    /// saves but the job update doesn't. Refund logic reads the ledger, not this value.
    /// </summary>
    public int CreditsCharged { get; set; }

    /// <summary>Developer-facing reason set when the job ends up <see cref="AiStudioJobStatus.Failed"/>.</summary>
    public string? FailureReason { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }

    /// <summary>
    /// SQL Server rowversion for optimistic concurrency. A single background worker drives status forward,
    /// but Hangfire can hand the same Queued job to a second worker (e.g. the first one stalls past its
    /// timeout). Without this, both workers would pass the Queued check, both charge credits, both render.
    /// This token makes the first SaveChanges the real claim: the losing worker's write throws
    /// <c>DbUpdateConcurrencyException</c> before it reaches the credit charge, so it just gives up quietly.
    /// </summary>
    public byte[] RowVersion { get; set; } = [];

    public ICollection<AiStudioAsset> Assets { get; set; } = [];

    /// <summary>
    /// Moves a new job from <see cref="AiStudioJobStatus.AwaitingSource"/> to
    /// <see cref="AiStudioJobStatus.Queued"/> once its source image is stored. Called by the create
    /// handler only, so a job without a source key never becomes processable.
    /// </summary>
    public Result MarkQueued() => Transition(AiStudioJobStatus.AwaitingSource, AiStudioJobStatus.Queued);

    public Result StartValidating() => Transition(AiStudioJobStatus.Queued, AiStudioJobStatus.Validating);

    public Result StartBackgroundRemoval() =>
        Transition(AiStudioJobStatus.Validating, AiStudioJobStatus.RemovingBackground);

    /// <summary>Enters the rendering step and records the credits charged.</summary>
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

    /// <summary>Fails the job from any non-terminal state. Already-terminal jobs are rejected, so this is safe to call twice.</summary>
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
