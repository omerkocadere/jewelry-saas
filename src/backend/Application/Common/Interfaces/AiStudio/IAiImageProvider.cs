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
    /// Each input stream is positioned at 0 and owned by the caller; each successful outcome's stream is owned by
    /// the caller too. Provider faults come back as failed entries — only caller-cancellation escapes as an exception.
    /// </summary>
    Task<IReadOnlyList<Result<Stream>>> GenerateVariationsAsync(
        IReadOnlyList<Stream> imageInputs,
        IReadOnlyList<RenderSpec> specs,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Pixel-upscales a finished render to the configured print-grade long edge (Print/4K, playbook §6) and
    /// returns the WebP master. A pure pixel operation — the image content is preserved exactly, which is the
    /// whole contract ("beğenirse upscale", never regenerate). <paramref name="image"/> is the stored WebP
    /// variation, seekable and positioned at 0; the returned stream is positioned at 0 and owned by the caller.
    /// </summary>
    Task<Result<Stream>> UpscaleAsync(Stream image, CancellationToken cancellationToken);
}
