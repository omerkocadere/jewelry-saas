namespace KuyumSmart.Domain.AiStudio.Studio;

/// <summary>
/// Domain errors for the AI Studio render pipeline.
/// Pattern: {Entity}.{Feature}.{ErrorType}. DeveloperMessage is English (localized via AppTranslations by Code).
/// </summary>
public static class AiStudioErrors
{
    // ─── Job creation ─────────────────────────────────────────────────────────
    public static readonly Error ModuleNotEnabled = Error.Forbidden(
        "AiStudio.Create.ModuleNotEnabled",
        "AI Studio is not enabled for this tenant's subscription plan."
    );

    /// <summary>Both reproduce sources named at once. A contradiction rather than a preference: each names a
    /// different recipe, so honouring one means silently dropping the other. The frontend models them as a
    /// union and cannot send both — nothing on the wire enforces that, which is why this exists.</summary>
    public static readonly Error ConflictingRecipeSources = Error.Problem(
        "AiStudio.Create.ConflictingRecipeSources",
        "A render job can reproduce a library asset or a gallery inspiration, but not both."
    );

    /// <summary>No scene picked, and no reproduce source to take one from. It used to fall through to the
    /// hidden "auto" row, whose sentence names no surface, no light and no palette — so choosing nothing
    /// bought the dullest render the system makes, and no screen said so.</summary>
    public static readonly Error SceneRequired = Error.Problem(
        "AiStudio.Create.SceneRequired",
        "Pick a scene, or reproduce a library asset or gallery inspiration to take one from."
    );

    /// <summary>A reproduce source id that cannot name a row. Rejected here rather than as a not-found later,
    /// because it says the request is malformed, not that the row is gone.</summary>
    public static readonly Error InvalidRecipeSource = Error.Problem(
        "AiStudio.Create.InvalidRecipeSource",
        "The reproduce source id must be a positive number."
    );

    // ─── Retrieval ────────────────────────────────────────────────────────────
    public static Error NotFound(int id) =>
        Error.NotFound("AiStudio.Get.NotFound", "AI Studio job with ID {0} was not found.", id);

    public static Error AssetNotFound(int id) =>
        Error.NotFound("AiStudio.Asset.NotFound", "AI Studio asset with ID {0} was not found.", id);

    // ─── Rendering ────────────────────────────────────────────────────────────
    public static readonly Error SourceImageMissing = Error.Failure(
        "AiStudio.Render.SourceMissing",
        "The job has no stored source image; creation was interrupted before the upload completed."
    );

    // Surfaced when the background runner re-receives a job that was already mid-flight (e.g. the worker
    // crashed or shut down between steps). The forward-only lifecycle makes partial state unsafe to resume,
    // so the job is failed cleanly and any charged credits refunded; the tenant simply re-creates it.
    public static readonly Error RenderInterrupted = Error.Failure(
        "AiStudio.Render.Interrupted",
        "Rendering was interrupted before completion (worker restart) and cannot be resumed; please try again."
    );

    // Surfaced when a job is delivered to the runner having NEVER started — it sat Queued past
    // AiStudioJob.UnclaimedAfter because the process died between its commit and its enqueue, and the sweeper
    // has just re-delivered it. Distinct from RenderInterrupted: nothing ran, so nothing was charged and there is
    // nothing to refund. It is failed rather than rendered because by now the jeweler has given up waiting and
    // re-submitted the same request, and rendering it would bill a second time for one intent.
    public static readonly Error RenderNeverStarted = Error.Failure(
        "AiStudio.Render.NeverStarted",
        "Rendering never began (the request was lost before it reached the queue); please try again."
    );

    /// <summary>The job's creative direction is gone AND so is the <c>auto</c> fallback — a seeding or migration
    /// fault, never anything the jeweler did.</summary>
    public static Error DirectionMissing(string requested, string fallback) =>
        Error.Failure(
            "AiStudio.Render.DirectionMissing",
            $"Neither the '{requested}' creative direction nor the '{fallback}' fallback exists."
        );

    /// <summary>
    /// The job never got past <see cref="AiStudioJobStatus.AwaitingSource"/> — its source image was still being
    /// uploaded when the process died, so the row is an orphan no pipeline can ever process.
    /// <para>Distinct from <see cref="RenderInterrupted"/> on purpose: that one says rendering was interrupted,
    /// which is simply untrue here and sends whoever reads it looking for a render that never began.</para>
    /// </summary>
    public static readonly Error SourceUploadIncomplete = Error.Failure(
        "AiStudio.Render.SourceUploadIncomplete",
        "The source image upload never completed, so the job could not be processed."
    );

    /// <summary>
    /// The creative-set planner could not produce a usable plan, and falling back to deterministic ones is
    /// disabled (<c>AiStudio:Planner:ThrowOnFailure</c>, on by default).
    /// <para>Its own code rather than the generic one because the cause is known and specific: the jeweler's
    /// request was fine, the planning step was not, and a retry is genuinely likely to succeed.</para>
    /// </summary>
    public static readonly Error ScenePlanningFailed = Error.ServiceUnavailable(
        "AiStudio.Render.ScenePlanningFailed",
        "The creative planner did not return a usable plan for this set, and deterministic fallback plans are disabled."
    );

    /// <summary>An Edit job reached the runner with no instruction. Its validator guarantees one at creation, so
    /// this means creation was interrupted after the row was written and before the check landed.</summary>
    public static readonly Error EditInstructionMissing = Error.Failure(
        "AiStudio.Render.EditInstructionMissing",
        "The edit job carries no instruction; creation should have rejected it."
    );

    /// <summary>Contract breach: the provider owes exactly one outcome per requested variation, in order. Thrown
    /// before the results are consumed so a provider-side drift fails cleanly (and refunds) instead of surfacing
    /// as an index-out-of-range after the credits are already spent.</summary>
    public static Error ProviderOutcomeMismatch(int returned, int expected) =>
        Error.Failure(
            "AiStudio.Render.ProviderOutcomeMismatch",
            $"The image provider returned {returned} outcome(s) for {expected} requested variation(s)."
        );

    /// <summary>Last-resort code for an exception with no <see cref="Error"/> of its own — a genuine bug rather
    /// than a handled outcome. Exists so that EVERY failed job carries a resolvable code and the frontend never
    /// has to fall back to raw developer text.</summary>
    public static readonly Error RenderUnexpected = Error.Failure(
        "AiStudio.Render.Unexpected",
        "The render failed unexpectedly."
    );

    // ─── Provider (fal.ai / S5) ───────────────────────────────────────────────
    // Surfaced only in the job's failureReason (developer text) — not localized.
    public static Error ProviderRequestFailed(string step) =>
        Error.ServiceUnavailable(
            "AiStudio.Provider.RequestFailed",
            $"The image provider request failed during '{step}'."
        );

    public static Error ProviderTimedOut(string step) =>
        Error.ServiceUnavailable(
            "AiStudio.Provider.TimedOut",
            $"The image provider did not finish '{step}' within the allotted time."
        );

    public static Error ProviderReturnedNoImage(string step) =>
        Error.Failure("AiStudio.Provider.NoImage", $"The image provider returned no image for '{step}'.");

    /// <summary>
    /// The provider answered the submit call with an error status — a DEFINITIVE rejection: the request never
    /// entered fal's queue, so nothing was billed. This is the one failure class where a silent re-submit cannot
    /// double-bill, which is why it is the only class the provider retries (once); every other provider error is
    /// ambiguous-or-billed and is never retried (the §12 double-billing guard).
    /// </summary>
    public static Error ProviderRejected(string step) =>
        Error.ServiceUnavailable(
            "AiStudio.Provider.Rejected",
            $"The image provider rejected the '{step}' submit (request never queued; nothing billed)."
        );

    /// <summary>
    /// Split out of <see cref="ProviderRejected"/> because it is a different KIND of failure with a different
    /// owner. A plain rejection is about the request — a payload the model would not take, a scene moderation
    /// refused — and the next tenant's job is unaffected. THIS one says the vendor account itself cannot serve
    /// anything: balance exhausted, key revoked or expired.
    /// <para>KuyumSmart renders every tenant through ONE vendor account, so this is never a single job's bad luck.
    /// Until an operator tops up or rotates the key, the next job of EVERY tenant fails identically — and each
    /// one charges and refunds credits on the way. Nothing the jeweler can do fixes it, which is exactly why it
    /// must not be reported to them, or logged by us, as an ordinary rejection.</para>
    /// </summary>
    public static Error ProviderAccountUnusable(string step) =>
        Error.ServiceUnavailable(
            "AiStudio.Provider.AccountUnusable",
            $"The image provider account cannot serve requests (no balance, or a revoked/expired key), so '{step}' "
                + "was refused before it entered the queue; nothing was billed by the vendor."
        );

    // ─── Storage ──────────────────────────────────────────────────────────────
    // Surfaced in the job's failureReason (developer text). Carries only the operation context (which step +
    // key failed); the raw SDK exception — which can expose bucket names/ARNs/request IDs — is captured by the
    // storage adapter's structured logging, not embedded here. Mirrors ImageErrors' no-leak policy.
    public static Error StorageFailed(string operation) =>
        Error.Failure("AiStudio.Storage.Failed", $"Storage operation '{operation}' failed.");

    // ─── State machine ────────────────────────────────────────────────────────
    public static readonly Error InvalidStateTransition = Error.Problem(
        "AiStudio.Job.InvalidStateTransition",
        "The job is not in a valid state for this operation."
    );

    // ─── Print/4K upscale ─────────────────────────────────────────────────────
    // Upscaling an image that is itself a 4K upscale would charge a credit for zero gain (the pixels are
    // already at the print target). The frontend hides the button on upscaled items; this guards the API.
    public static readonly Error AlreadyUpscaled = Error.Conflict(
        "AiStudio.Upscale.AlreadyUpscaled",
        "This image is already a 4K print master; upscaling it again would not improve it."
    );

    // ─── Product-path source ("üründen üret") ─────────────────────────────────
    // Covers both "no such image" and "image on another tenant's product" — the lookup runs through the
    // tenant-filtered Products set, so the two cases are indistinguishable by design (no existence leak).
    public static Error ProductImageNotFound(int id) =>
        Error.NotFound("AiStudio.Create.ProductImageNotFound", "Product image with ID {0} was not found.", id);

    // ─── Product linking ──────────────────────────────────────────────────────
    public static Error ProductImageLimitReached(int max) =>
        Error.Conflict(
            "AiStudio.Link.ProductImageLimitReached",
            "The product already has the maximum of {0} images.",
            max
        );

    /// <summary>The gallery slot chosen in the "replace" flow no longer exists on that product — e.g. it was
    /// deleted from another tab between picking and confirming. The client should refresh the gallery.</summary>
    public static Error ReplaceTargetNotFound(int id) =>
        Error.NotFound(
            "AiStudio.Link.ReplaceTargetNotFound",
            "The gallery image to replace (ID {0}) was not found on this product.",
            id
        );
}
