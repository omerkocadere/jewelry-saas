using KuyumSmart.Application.AiStudio.Studio.Rendering;

namespace KuyumSmart.Application.Common.Interfaces.AiStudio;

/// <summary>
/// Abstraction over the AI image backend. Two implementations sit behind this seam with no caller changes:
/// <c>StubAiImageProvider</c> (the default) and the real <c>FalAiImageProvider</c> (fal.ai), selected via
/// <c>AiStudio:Provider=FalAi</c>. The concrete edit / background-removal models are configuration-driven.
/// </summary>
/// <remarks>
/// Returned streams are positioned at 0 and owned by the caller (the caller disposes them).
/// </remarks>
public interface IAiImageProvider
{
    /// <summary>
    /// Removes the background from the image at <paramref name="imageUrl"/> and returns a WebP stream.
    /// The URL must be externally accessible (presigned S3 or signed CloudFront) for the duration of the call.
    /// Returned stream is positioned at 0 and owned by the caller.
    /// </summary>
    Task<Result<Stream>> RemoveBackgroundAsync(string imageUrl, CancellationToken cancellationToken);

    /// <summary>
    /// Renders one output per entry in <paramref name="specs"/> and returns PER-VARIATION outcomes in spec order —
    /// partial success is the caller's to handle: deliver the winners, refund only the losers. Each spec carries
    /// its own composed prompt and seed (the scene composer makes every variation distinct); model id and output
    /// size are shared across specs. <paramref name="imageInputs"/> is sent as the model's <c>image_urls</c> array:
    /// a single cleaned product today; the same seam carries a style reference / several products to compose later.
    /// Inputs are <see cref="ProviderImageInput"/>s so stored objects travel as URLs (fal fetches them itself)
    /// and only in-memory bytes are inlined; input streams stay owned by the caller, each successful outcome's
    /// stream is owned by the caller too. Provider faults come back as failed entries — only caller-cancellation
    /// escapes as an exception.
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
    /// probes only the image header for dimensions and fal downloads the full bytes itself — the multi-MB
    /// master never travels through our server. Returned stream is positioned at 0 and owned by the caller.
    /// </summary>
    Task<Result<Stream>> UpscaleAsync(string imageUrl, CancellationToken cancellationToken);
}
