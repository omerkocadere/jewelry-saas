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

    public static Error PresetNotFound(int id) =>
        Error.NotFound("AiStudio.Create.PresetNotFound", "AI Studio preset with ID {0} was not found.", id);

    public static readonly Error PresetInactive = Error.Conflict(
        "AiStudio.Create.PresetInactive",
        "The selected AI Studio preset is no longer available."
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

    // The preset is validated and delete-restricted at job creation, so a missing one at render time means it
    // was force-removed out of band; the render fails cleanly (and refunds) rather than rendering a default scene.
    public static Error PresetMissing(int id) =>
        Error.Failure(
            "AiStudio.Render.PresetMissing",
            "AI Studio preset with ID {0} was not found at render time.",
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

    // ─── Product linking ──────────────────────────────────────────────────────
    public static Error ProductImageLimitReached(int max) =>
        Error.Conflict(
            "AiStudio.Link.ProductImageLimitReached",
            "The product already has the maximum of {0} images.",
            max
        );
}
