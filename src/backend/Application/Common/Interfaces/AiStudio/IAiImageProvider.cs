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
    /// Generates <paramref name="count"/> variations from the cleaned source following <paramref name="spec"/>
    /// (composed prompt + per-preset seed). Stub: deterministic preset-distinct tint/contrast shifts.
    /// </summary>
    Task<Result<IReadOnlyList<Stream>>> GenerateVariationsAsync(
        Stream cleanedSource,
        int count,
        RenderSpec spec,
        CancellationToken cancellationToken
    );
}
