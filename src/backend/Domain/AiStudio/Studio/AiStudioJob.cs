using System.Linq.Expressions;

namespace KuyumSmart.Domain.AiStudio.Studio;

/// <summary>
/// A render request: one source image turned into N variations. Status only moves forward, through the
/// guarded methods below. Only the background processor calls them.
/// </summary>
public sealed class AiStudioJob : BaseAuditableEntity<int>, ITenantEntity
{
    /// <summary>
    /// How long a job may sit <see cref="AiStudioJobStatus.Queued"/> before it counts as never delivered.
    /// <para>
    /// A Queued job is waiting on one thing only: a worker picking it up. The queue is notification-driven, so
    /// that normally takes well under a second — this is already orders of magnitude past normal. What it
    /// catches is the one failure nothing else can: when the process dies between this row's commit and its
    /// enqueue, no queue entry exists to ever re-deliver it, so without a bound the job waits forever.
    /// </para>
    /// Deliberately far tighter than <see cref="StalledAfter"/>, and that distinction is the point: a job that
    /// has never started is waiting on delivery, not on a render, so holding it to the render budget would make
    /// the jeweler stare at a spinner for minutes over a job that was lost in the first second.
    /// </summary>
    public static readonly TimeSpan UnclaimedAfter = TimeSpan.FromMinutes(2);

    /// <summary>
    /// How long a job that HAS been claimed may go without finishing before it counts as stalled.
    /// <para>
    /// This one has to clear a real render: the provider poll timeout (<c>AiStudio:Queue:PollTimeoutSeconds</c>,
    /// capped at 300s) plus source prepare, the concurrent variation downloads, re-encoding and asset uploads.
    /// Cutting beneath that would cancel and refund work the jeweler is still waiting for, so the budget is
    /// pinned to the poll-timeout ceiling by <c>AiStudioStalenessBudgetTests</c> — change either and that test
    /// says which two disagree. It moved 5 min → 7 min when the poll ceiling moved 180s → 300s; the number is a
    /// consequence of that ceiling, never a figure to tune on its own.
    /// </para>
    /// </summary>
    public static readonly TimeSpan StalledAfter = TimeSpan.FromMinutes(7);

    /// <summary>
    /// True while nothing can have been enqueued for this job yet — it is either waiting for its source upload
    /// to finish or has been committed but not yet picked up.
    /// <para>
    /// This is the ONLY set an age-based sweep may cancel. A job past these states was demonstrably delivered to
    /// a worker, so age says nothing about whether it is stuck: it may be rendering perfectly well and merely
    /// slow, and cancelling it destroys work the jeweler already paid for. Recovery for those belongs to
    /// Hangfire's invisibility timeout, which fires on a worker that stopped renewing its lock rather than on a
    /// clock.
    /// </para>
    /// </summary>
    public bool IsPreQueue => Status is AiStudioJobStatus.Queued or AiStudioJobStatus.AwaitingSource;

    /// <summary>
    /// Whether this job has outlived the budget for whatever it is actually waiting on — delivery when still
    /// <see cref="AiStudioJobStatus.Queued"/>, the render itself once claimed. Terminal jobs are not considered;
    /// callers filter those out first.
    /// </summary>
    public bool IsPastBudget(DateTimeOffset now) =>
        Created < now - (Status == AiStudioJobStatus.Queued ? UnclaimedAfter : StalledAfter);

    /// <summary>
    /// <see cref="IsPastBudget"/> as a query predicate, so the sweeper (which hunts abandoned jobs) and the
    /// active-job query (which must not present one as running) can never disagree about where the line is —
    /// they read the same rule rather than each rebuilding it from the constants.
    /// </summary>
    public static Expression<Func<AiStudioJob, bool>> PastBudget(DateTimeOffset now)
    {
        // Materialized outside the tree so EF sends two plain parameters instead of trying to translate the
        // TimeSpan arithmetic itself.
        var unclaimedCutoff = now - UnclaimedAfter;
        var stalledCutoff = now - StalledAfter;

        return job =>
            job.Status == AiStudioJobStatus.Queued ? job.Created < unclaimedCutoff : job.Created < stalledCutoff;
    }

    /// <summary>
    /// The complement of <see cref="PastBudget"/> — a job still plausibly progressing.
    /// <para>Negated from that expression rather than written out with the comparisons flipped: a hand-mirrored
    /// copy is a second place to edit when a budget changes, and the two can disagree while both still
    /// compile.</para>
    /// </summary>
    public static Expression<Func<AiStudioJob, bool>> WithinBudget(DateTimeOffset now)
    {
        var pastBudget = PastBudget(now);

        return Expression.Lambda<Func<AiStudioJob, bool>>(
            Expression.Not(pastBudget.Body),
            pastBudget.Parameters
        );
    }

    public int TenantId { get; set; }

    /// <summary>S3 key of the validated, normalized source image.</summary>
    public string SourceImageKey { get; set; } = string.Empty;

    /// <summary>The creative direction (spec §4) this job renders against. Empty resolves to the hidden "auto"
    /// direction. Stored as the stable key (not an FK) so a later rename/removal never breaks job history.</summary>
    public string CreativeDirectionKey { get; set; } = string.Empty;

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

    /// <summary>When this job reuses a previous variation's recipe ("generate in the style of that image"),
    /// this is the source asset id. Null for normal generations.</summary>
    public int? SourceRecipeAssetId { get; set; }

    /// <summary>When this job reproduces a curated gallery inspiration ("generate one like this"), the
    /// <c>AiStudioInspiration</c> id. Plain reference, no FK, like <see cref="SourceRecipeAssetId"/> — de-listing
    /// or deleting the inspiration later must not affect job history.
    /// <para>A PARALLEL pointer rather than a reuse of <see cref="SourceRecipeAssetId"/>, and that is the whole
    /// tenant-isolation mechanism: the inspiration is platform-owned, so resolving it needs no cross-tenant asset
    /// lookup. The source asset is never queried, never named in a DTO, and never reaches the client — there is
    /// nothing to leak. Mutually exclusive with <see cref="SourceRecipeAssetId"/>; the create validator enforces
    /// it, since two recipe sources is a contradiction the client's union type prevents but the wire does
    /// not.</para></summary>
    public int? SourceInspirationId { get; set; }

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
    public decimal CreditsCharged { get; set; }

    /// <summary>
    /// What the image VENDOR billed for this job, in the vendor's own credit unit — the cost side of
    /// <see cref="CreditsCharged"/>'s revenue side. Null when the vendor reports no cost (fal today, and every
    /// row written before this column existed); deliberately not 0, which would read as a genuinely free job.
    /// <para>Recorded because the two numbers move independently and nothing else captures it: an upscale bills
    /// the tenant a flat credit while kie's price doubles with the factor, so the same 1.0 credit can cost us
    /// 10 or 20 of theirs depending only on the source channel. Without this column that gap is invisible, and
    /// answering "what does this operation cost us" means running the operation by hand and reading the
    /// vendor's dashboard.</para>
    /// </summary>
    public decimal? VendorCredits { get; set; }

    /// <summary>Developer-facing reason set when the job ends up <see cref="AiStudioJobStatus.Failed"/>. Step-
    /// tagged free text ("[render] AiStudio.Provider.TimedOut: …") for logs and support — NEVER shown to the
    /// jeweler, and never sent to the client: it has carried raw vendor error bodies, S3 operation names and
    /// model ids. Use <see cref="FailureCode"/> for anything user-facing.</summary>
    public string? FailureReason { get; set; }

    /// <summary>
    /// The <c>Error.Code</c> behind <see cref="FailureReason"/> ("AiStudio.Provider.AccountUnusable"), stored as
    /// its own column so the user-facing message can be resolved at READ time, in the reader's own language.
    /// <para>The runner cannot do that translation itself: it is a Hangfire background worker with no request and
    /// therefore no <c>Accept-Language</c>. Freezing one language into the row at write time would also be wrong
    /// the moment the jeweler switches languages. Storing the code and letting <c>ILocalizer</c> resolve it per
    /// read is what makes the same row read correctly in tr, en and de.</para>
    /// </summary>
    public string? FailureCode { get; set; }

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
    public Result StartRendering(decimal creditsCharged)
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

    /// <summary>Fails the job from any non-terminal state. Already-terminal jobs are rejected, so this is safe to
    /// call twice. Both halves of the diagnosis are required: <paramref name="code"/> is what the jeweler's
    /// message is resolved from, <paramref name="reason"/> is what an engineer reads.</summary>
    public Result Fail(string code, string reason, DateTimeOffset now)
    {
        if (Status is AiStudioJobStatus.Completed or AiStudioJobStatus.Failed)
            return Result.Failure(AiStudioErrors.InvalidStateTransition);

        Status = AiStudioJobStatus.Failed;
        FailureCode = code;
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
