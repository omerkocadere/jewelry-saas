using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Application.Common.Interfaces.AiStudio;

/// <summary>
/// Abstraction over the AI image backend. Three implementations sit behind this seam with no caller changes:
/// <c>StubAiImageProvider</c> (the default) and the real queue-based providers for fal.ai and kie.ai, selected
/// via <c>AiStudio:Provider</c> and switchable at runtime — both vendors are registered unconditionally and the
/// active one is resolved once per background job. The concrete models are configuration-driven.
/// </summary>
/// <remarks>
/// Returned streams are positioned at 0 and owned by the caller (the caller disposes them).
/// </remarks>
public interface IAiImageProvider
{
    /// <summary>
    /// The edit model id this provider will use for <paramref name="tier"/>, read live from configuration so a
    /// model change takes effect on the next job without a restart. Exposed so the runner can fill
    /// <see cref="RenderSpec.ModelId"/> and stamp provenance on the persisted asset without reaching into a
    /// specific vendor's options section — and because it is the same instance that renders, the recorded model
    /// can never disagree with the model that actually ran.
    /// </summary>
    string EditModelFor(AiImageTier tier);

    /// <summary>
    /// What the vendor has billed across every request this instance made, in the vendor's own credit unit —
    /// not our tenant-facing credit, which is a separate price list. Null when the vendor reports no cost
    /// (not 0, which would read as "this job was free").
    /// <para>An instance total rather than a per-call return value: the provider is registered scoped and
    /// Hangfire opens one scope per job, so an instance never outlives the job that reads it. Read it after the
    /// work completes.</para>
    /// </summary>
    decimal? VendorCreditsUsed { get; }

    /// <summary>The pixel-upscale model id this provider will use. Same provenance contract as
    /// <see cref="EditModelFor"/>.</summary>
    string UpscaleModelId { get; }

    /// <summary>
    /// Turns the stored source at <paramref name="imageUrl"/> into the input the edit models should receive, and
    /// decides HOW it travels: the provider owns that choice because only it knows what its vendor accepts.
    /// <para>
    /// On the default direct-edit path (<c>SkipBackgroundRemoval</c>) this is the source URL passed straight
    /// through — no bytes cross this server at all. With cutout enabled it is the background-removed product as
    /// in-memory PNG bytes, which only a vendor that accepts inline image data can consume.
    /// </para>
    /// The returned input is owned by the caller and must be disposed (a URL input disposes to nothing).
    /// </summary>
    Task<Result<ProviderImageInput>> PrepareSourceAsync(string imageUrl, CancellationToken cancellationToken);

    /// <summary>
    /// Renders one output per entry in <paramref name="specs"/> and returns PER-VARIATION outcomes in spec order —
    /// partial success is the caller's to handle: deliver the winners, refund only the losers. Each spec carries
    /// its own composed prompt and seed (the scene composer makes every variation distinct); model id and output
    /// size are shared across specs. <paramref name="imageInputs"/> is sent as the model's image-input array:
    /// a single prepared product today; the same seam carries a style reference / several products later.
    /// Inputs are <see cref="ProviderImageInput"/>s so stored objects travel as URLs (the vendor fetches them
    /// itself) and only in-memory bytes are inlined; input streams stay owned by the caller, each successful
    /// outcome's stream is owned by the caller too. Provider faults come back as failed entries — only
    /// caller-cancellation escapes as an exception.
    /// </summary>
    Task<IReadOnlyList<Result<Stream>>> GenerateVariationsAsync(
        IReadOnlyList<ProviderImageInput> imageInputs,
        IReadOnlyList<RenderSpec> specs,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Pixel-upscales the finished render at <paramref name="imageUrl"/> to the configured print-grade long
    /// edge (Print/4K, playbook §6) and returns the WebP master. A pure pixel operation — the image content is
    /// preserved exactly, which is the whole contract ("beğenirse upscale", never regenerate). The URL must be
    /// externally accessible (presigned S3 or signed CloudFront) for the duration of the call: the provider
    /// probes only the image header for dimensions and the vendor downloads the full bytes itself — the multi-MB
    /// master never travels through our server. Returned stream is positioned at 0 and owned by the caller.
    /// </summary>
    Task<Result<Stream>> UpscaleAsync(string imageUrl, CancellationToken cancellationToken);
}
