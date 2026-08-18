using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;

namespace KuyumSmart.Infrastructure.Services.Images;

/// <summary>
/// JPEG encoding for the one job WebP cannot do: handing a jeweler a file that opens everywhere.
/// </summary>
/// <remarks>
/// WebP stays the storage and in-app display format — on a photograph it is roughly an order of magnitude
/// smaller than PNG at a quality difference no viewer can see, and <see cref="WebpEncoding"/> explains the
/// ladder. Export is the opposite problem: the downloaded file leaves our world and lands in a print shop's
/// workflow, a marketplace's upload validator, or a pre-2022 Photoshop, and a fair number of those still
/// reject <c>.webp</c>. JPEG is the format all of them accept, and on a photograph it is WebP's visual equal.
/// <para>PNG would be the wrong answer to that same problem: the stored master is already lossy, so encoding
/// it to PNG cannot recover anything — it would only write the identical picture into a file many times the
/// size. PNG earns its bytes on transparency or line art, and an export of an opaque photograph is neither.</para>
/// </remarks>
public static class JpegEncoding
{
    /// <summary>
    /// Export quality for downloads. Q92 against a Q90 WebP master: high enough that this second (and final)
    /// generation is visually transparent, and — being ≥ 91 — it pairs with 4:4:4 chroma rather than the 4:2:0
    /// ImageSharp would otherwise choose, which is what keeps a coloured stone's edge from smearing.
    /// </summary>
    public const int ExportQuality = 92;

    /// <summary>
    /// Encodes <paramref name="source"/> as JPEG at its full size. Returns a seekable stream positioned at 0;
    /// the caller owns and disposes it.
    /// </summary>
    /// <remarks>
    /// No resize overload, because nothing needs one: an export is always the full-resolution master (see
    /// <c>IAiStudioAssetService.ExportForDownloadAsync</c>). Should a shrunk JPEG ever earn its place, it is one line
    /// over <see cref="ImageEncoding.EncodeResizedAsync"/> — the same primitive <see cref="WebpEncoding"/> uses.
    /// </remarks>
    public static Task<MemoryStream> EncodeAsync(Image source, CancellationToken cancellationToken = default) =>
        ImageEncoding.EncodeResizedAsync(source, maxSize: null, Encoder, cancellationToken);

    // Stateless and thread-safe, so one shared instance serves every export.
    private static readonly JpegEncoder Encoder = new()
    {
        Quality = ExportQuality,
        ColorType = JpegColorType.YCbCrRatio444,
    };
}
