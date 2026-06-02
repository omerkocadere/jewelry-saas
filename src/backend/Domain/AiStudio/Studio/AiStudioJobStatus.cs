namespace KuyumSmart.Domain.AiStudio.Studio;

/// <summary>
/// Forward-only lifecycle of an AI Studio render job. The background processor is the only writer;
/// transitions are guarded by methods on <see cref="AiStudioJob"/>.
/// </summary>
public enum AiStudioJobStatus
{
    /// <summary>Created and source stored; waiting for the processor to pick it up.</summary>
    Queued = 0,

    /// <summary>
    /// Row inserted but the source image is not yet stored — NOT processable. The create handler uses this
    /// as the initial state (the source key embeds the job id, so the row must exist first) and flips it to
    /// <see cref="Queued"/> only after the upload succeeds. Despite its higher int value this precedes
    /// <see cref="Queued"/> in the lifecycle; a job left here means create was interrupted mid-upload.
    /// </summary>
    AwaitingSource = 6,

    /// <summary>Processor has claimed the job and is validating inputs.</summary>
    Validating = 1,

    /// <summary>Background-removal step (stub passthrough in S2; real BiRefNet in S5).</summary>
    RemovingBackground = 2,

    /// <summary>Credits consumed; variations being generated and uploaded.</summary>
    Rendering = 3,

    /// <summary>All variations produced and persisted as library assets.</summary>
    Completed = 4,

    /// <summary>Terminal failure; credits (if charged) have been refunded.</summary>
    Failed = 5,
}
