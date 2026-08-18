using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.Processing;

namespace KuyumSmart.Infrastructure.Services.Images;

/// <summary>
/// The single resize-then-encode primitive behind every image output path, so the sizing policy can never
/// drift between output formats. The format-specific quality ladders sit on top: <see cref="WebpEncoding"/>
/// for everything stored or displayed in-app, <see cref="JpegEncoding"/> for the files a jeweler downloads.
/// </summary>
internal static class ImageEncoding
{
    /// <summary>
    /// Encodes <paramref name="source"/> with <paramref name="encoder"/>, first shrinking a copy so its longest
    /// side fits within <paramref name="maxSize"/> px (<see cref="ResizeMode.Max"/> — aspect ratio preserved, no
    /// crop or pad). A null or non-positive <paramref name="maxSize"/> encodes at full size. Never upscales: a
    /// source already inside the bound is encoded untouched, which also skips a pointless clone. Returns a
    /// seekable stream positioned at 0; the caller owns and disposes it.
    /// </summary>
    public static async Task<MemoryStream> EncodeResizedAsync(
        Image source,
        int? maxSize,
        IImageEncoder encoder,
        CancellationToken cancellationToken
    )
    {
        // Two guards in one: ResizeMode.Max would enlarge a smaller image up to the bound, so we only ever
        // shrink; and a non-positive bound means "no resize" rather than a Size(0,0) ImageSharp throws on.
        if (maxSize is not int cap || cap <= 0 || Math.Max(source.Width, source.Height) <= cap)
            return await EncodeAsync(source, encoder, cancellationToken);

        using var clone = source.Clone(x =>
            x.Resize(new ResizeOptions { Size = new Size(cap, cap), Mode = ResizeMode.Max })
        );
        return await EncodeAsync(clone, encoder, cancellationToken);
    }

    private static async Task<MemoryStream> EncodeAsync(
        Image source,
        IImageEncoder encoder,
        CancellationToken cancellationToken
    )
    {
        var ms = new MemoryStream();
        await source.SaveAsync(ms, encoder, cancellationToken);
        ms.Position = 0;
        return ms;
    }
}
