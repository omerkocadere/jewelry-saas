using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.Processing;

namespace KuyumSmart.Infrastructure.Services.Images;

/// <summary>
/// Single source of truth for WebP encoding across every image path (product variants, AI Studio
/// sources/variations, provider re-encodes). Centralizing the encode + resize pattern keeps quality
/// settings consistent and avoids the lossy-encoder boilerplate being duplicated per service.
/// </summary>
/// <remarks>
/// Lossy WebP is used everywhere on purpose: the lossless encoder makes a large unmanaged allocation
/// that can OOM at <see cref="ImageOptions.MaxResolution"/>. Lossy Q80–Q95 is visually indistinguishable
/// for product/jewelry photography at far smaller sizes.
/// </remarks>
public static class WebpEncoding
{
    /// <summary>Thumbnails (small/medium/large). 25–35% smaller than JPEG at equivalent visual quality.</summary>
    public const int ThumbnailQuality = 80;

    /// <summary>
    /// Full-resolution source. The single standard for both product and AI Studio sources — matches the
    /// frontend pre-compression quality, so re-encoding a browser-compressed WebP is near lossless.
    /// </summary>
    public const int SourceQuality = 90;

    /// <summary>On-demand resized downloads/exports — slightly lower since these are derived, transient outputs.</summary>
    public const int ResizedQuality = 85;

    /// <summary>
    /// Longest-side cap (px) for the full-resolution source variant — the single standard for both the
    /// product and AI Studio pipelines. Sized for the AI provider (fal.ai FLUX.2 pro edit): it accepts up to
    /// <b>9 MP of reference input</b> and renders at 1–4 MP. A 2048px-longest-side image is ~3–4 MP at most —
    /// safely under the 9 MP cap and at/above the model's output resolution, so it carries full usable detail.
    /// This is also a hard upper bound on purpose: a larger source (e.g. 4096px ≈ 16+ MP) would <b>exceed the
    /// 9 MP input limit and be rejected</b> by the provider, and the model downscales anyway. Below 2048 starts
    /// to starve AI editing and 2× print-upscaling. EncodeResizedAsync never upscales, so smaller sources keep
    /// their own size.
    /// </summary>
    public const int SourceMaxDimension = 2048;

    /// <summary>
    /// Encodes <paramref name="source"/> as lossy WebP without resizing. Returns a seekable
    /// <see cref="MemoryStream"/> positioned at 0; the caller owns and disposes it.
    /// </summary>
    public static async Task<MemoryStream> EncodeAsync(
        Image source,
        int quality,
        CancellationToken cancellationToken = default
    )
    {
        var ms = new MemoryStream();
        await source.SaveAsWebpAsync(ms, Encoder(quality), cancellationToken);
        ms.Position = 0;
        return ms;
    }

    /// <summary>
    /// Resizes a copy of <paramref name="source"/> so its longest side fits within <paramref name="maxSize"/> px
    /// (<see cref="ResizeMode.Max"/> — aspect ratio preserved, no crop/pad), encodes it as lossy WebP, and
    /// returns a seekable stream positioned at 0. Never upscales: if the source already fits, it is encoded
    /// untouched (avoids wasted bytes and an unnecessary clone). Caller disposes the result.
    /// </summary>
    public static async Task<MemoryStream> EncodeResizedAsync(
        Image source,
        int maxSize,
        int quality,
        CancellationToken cancellationToken = default
    )
    {
        // ResizeMode.Max would upscale a smaller image to the bound; guard so we only ever shrink.
        if (Math.Max(source.Width, source.Height) <= maxSize)
            return await EncodeAsync(source, quality, cancellationToken);

        using var clone = source.Clone(x =>
            x.Resize(new ResizeOptions { Size = new Size(maxSize, maxSize), Mode = ResizeMode.Max })
        );
        return await EncodeAsync(clone, quality, cancellationToken);
    }

    private static WebpEncoder Encoder(int quality) =>
        new() { Quality = quality, FileFormat = WebpFileFormatType.Lossy };
}
