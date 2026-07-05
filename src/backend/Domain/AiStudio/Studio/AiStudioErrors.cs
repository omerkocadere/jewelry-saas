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

    public static Error SceneNotFound(int id) =>
        Error.NotFound("AiStudio.Create.SceneNotFound", "AI Studio scene with ID {0} was not found.", id);

    public static readonly Error SceneInactive = Error.Conflict(
        "AiStudio.Create.SceneInactive",
        "The selected AI Studio scene is no longer available."
    );

    // The scene declares which light moods suit it (CompatibleLightModes); a mismatch is a client error —
    // the picker only offers compatible modes, so hitting this means a stale or hand-crafted request.
    public static readonly Error LightModeIncompatible = Error.Validation(
        "AiStudio.Create.LightModeIncompatible",
        "The selected light mode is not available for this scene."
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

    // The scene is validated and delete-restricted at job creation, so a missing one at render time means it
    // was force-removed out of band; the render fails cleanly (and refunds) rather than rendering a default scene.
    public static Error SceneMissing(int id) =>
        Error.Failure(
            "AiStudio.Render.SceneMissing",
            "AI Studio scene with ID {0} was not found at render time.",
            id
        );

    // Surfaced when the background runner re-receives a job that was already mid-flight (e.g. the worker
    // crashed or shut down between steps). The forward-only lifecycle makes partial state unsafe to resume,
    // so the job is failed cleanly and any charged credits refunded; the tenant simply re-creates it.
    public static readonly Error RenderInterrupted = Error.Failure(
        "AiStudio.Render.Interrupted",
        "Rendering was interrupted before completion (worker restart) and cannot be resumed; please try again."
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
