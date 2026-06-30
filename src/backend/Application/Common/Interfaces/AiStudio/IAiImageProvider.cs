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
    /// Generates one output per entry in <paramref name="specs"/> — each spec carries its own composed prompt and
    /// seed (the scene composer makes every variation distinct); model id and output size are shared across specs.
    /// <paramref name="imageInputs"/> is sent as the model's <c>image_urls</c> array: a single cleaned product
    /// today; the same seam carries a style reference / several products to compose later. Each input stream is
    /// positioned at 0 and owned by the caller. Output streams are returned in spec order.
    /// </summary>
    Task<Result<IReadOnlyList<Stream>>> GenerateVariationsAsync(
        IReadOnlyList<Stream> imageInputs,
        IReadOnlyList<RenderSpec> specs,
        CancellationToken cancellationToken
    );
}
