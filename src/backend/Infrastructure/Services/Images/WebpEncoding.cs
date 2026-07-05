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
/// Lossy WebP everywhere on purpose: the lossless encoder makes a large unmanaged allocation that can OOM
/// at <see cref="ImageOptions.MaxResolution"/>. The per-use-case quality ladder below (Q80→Q95) rises with
/// the output's permanence: display thumbnails stay light, masters and print keep full fidelity.
/// </remarks>
public static class WebpEncoding
{
    // ============================================================
    // Quality levels
    // ============================================================

    /// <summary>Small display tiles — product Small/Medium/Large variants and AI Studio scene thumbnails.
    /// Shown small; Q80 is the WebP sweet spot (higher just bloats bytes for a gain no one sees at tile size).</summary>
    public const int ThumbnailQuality = 80;

    /// <summary>Full-resolution masters (product + AI Studio source, fed to AI/zoom) and one-off export
    /// downloads — the Q90 baseline. Exports aren't stored or hot, so quality wins over a few bytes.</summary>
    public const int SourceQuality = 90;

    /// <summary>Print/4K upscale masters only: at ~4K/300 DPI, Q90 banding shows on smooth metal, and this
    /// variant's whole job is maximum fidelity — so the extra bytes are worth it.</summary>
    public const int PrintQuality = 95;

    // ============================================================
    // Sizing
    // ============================================================

    /// <summary>
    /// Longest-side cap (px) for the full-resolution source — one standard for product + AI Studio. Sized for
    /// the provider's edit models: ~2048px ≈ 3–4 MP stays under their ~9 MP input limit yet at/above their
    /// 1–4 MP output, so it keeps full usable detail without being rejected. EncodeResizedAsync never upscales.
    /// </summary>
    public const int SourceMaxDimension = 2048;

    // ============================================================
    // Encoding
    // ============================================================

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
