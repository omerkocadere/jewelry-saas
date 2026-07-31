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
/// at <see cref="ImageOptions.MaxResolution"/>. The quality ladder below (Q80 → Q85 → Q90, plus a Q95
/// print-only ceiling) rises with how much the bytes still have to survive, not merely how big the output is
/// shown: small grid/table tiles stay light; the largest variant a client is ever shown tops out at Q85
/// because it is the end of the line; the masters that get re-encoded downstream hold Q90 so loss never
/// compounds through a later generation; print/4K keeps Q95.
/// </remarks>
public static class WebpEncoding
{
    // ============================================================
    // Quality levels
    // ============================================================

    /// <summary>Small grid/table tiles — product Small/Medium variants only. Shown small; Q80 is the WebP
    /// sweet spot (higher just bloats bytes for a gain no one sees at tile size).</summary>
    public const int TileQuality = 80;

    /// <summary>
    /// The largest variant a client is ever shown — the product Large (detail page, and the RFID
    /// handheld's full-screen view). Q85 rather than <see cref="SourceQuality"/>: once Large moved to
    /// 1600 px it carries enough real detail that the last five quality points buy nothing a viewer can
    /// see, while costing a third of the file (measured: Q85 is 67% of Q90's bytes, Q80 is 56%). Q80 was
    /// rejected — at 1:1 it visibly softens woven-chain and mesh texture, which is exactly what a jewellery
    /// customer is judging.
    /// </summary>
    public const int DisplayQuality = 85;

    /// <summary>Full-resolution masters that are processed further rather than merely viewed: the product
    /// and AI Studio sources (fed to AI edit models and zoom), one-off export downloads, and AI Studio
    /// direction/scene cover art (hover-zoomed). Stays at Q90 because these are re-encoded downstream, and
    /// quality lost here compounds through every later generation — unlike <see cref="DisplayQuality"/>,
    /// which is the end of the line.</summary>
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
