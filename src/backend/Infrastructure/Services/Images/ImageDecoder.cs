using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.Processing;

namespace KuyumSmart.Infrastructure.Services.Images;

/// <summary>
/// Shared, hardened ImageSharp configuration and validation used by every image upload path
/// (product images and AI Studio assets). Only JPEG/PNG/WebP are registered (unknown formats rejected
/// at the decoder level); metadata is skipped on decode; frames are capped to defeat animated-frame
/// memory floods.
/// </summary>
/// <remarks>
/// Lives in the shared <c>Services.Images</c> namespace because both the product-image and AI-studio
/// services consume it. Error vocabulary is <see cref="ImageErrors"/> so image validation speaks one
/// language across the codebase.
/// </remarks>
public static class ImageDecoder
{
    /// <summary>JPEG/PNG/WebP only. One shared, thread-safe allocation across all requests.</summary>
    public static readonly SixLabors.ImageSharp.Configuration RestrictedConfig = new(
        new JpegConfigurationModule(),
        new PngConfigurationModule(),
        new WebpConfigurationModule()
    );

    /// <summary>MaxFrames=1 stops animated-frame floods; SkipMetadata=true (we strip it anyway).</summary>
    public static readonly DecoderOptions DecodeOptions = new()
    {
        Configuration = RestrictedConfig,
        MaxFrames = 1,
        SkipMetadata = true,
    };

    /// <summary>
    /// Validates format and dimensions against <paramref name="options"/> without decoding pixel data
    /// (header/identify only). Returns a specific <see cref="Error"/> on failure, or <c>null</c> on
    /// success. Requires a seekable stream and leaves it positioned at 0.
    /// </summary>
    public static async Task<Error?> ValidateAsync(Stream stream, ImageOptions options)
    {
        if (!stream.CanSeek)
            return ImageErrors.NonSeekableStream;

        if (stream.Length > options.MaxFileSizeBytes)
            return ImageErrors.FileTooLarge(options.MaxFileSizeBytes / 1024 / 1024);

        // Fast-fail header signature check. DetectFormatAsync advances the stream; reset after each read.
        var format = await Image.DetectFormatAsync(DecodeOptions, stream);
        stream.Position = 0;
        if (format is not (JpegFormat or PngFormat or WebpFormat))
            return ImageErrors.InvalidFormat;

        // Identify reads only headers — rejects out-of-range resolution before allocating pixel buffers.
        var info = await Image.IdentifyAsync(DecodeOptions, stream);
        stream.Position = 0;
        if (info is null)
            return ImageErrors.InvalidFormat;

        if (info.Width < options.MinResolution || info.Height < options.MinResolution)
            return ImageErrors.ResolutionTooLow(options.MinResolution);

        if (info.Width > options.MaxResolution || info.Height > options.MaxResolution)
            return ImageErrors.ResolutionTooHigh(options.MaxResolution);

        return null;
    }

    /// <summary>
    /// Bakes EXIF orientation into the pixel data (mobile cameras encode rotation in metadata), then
    /// strips all embedded metadata profiles (privacy: GPS/camera/author/IPTC — also shrinks output).
    /// Call before stripping metadata so rotation is preserved.
    /// </summary>
    public static void NormalizeInPlace(Image image)
    {
        image.Mutate(x => x.AutoOrient());
        image.Metadata.ExifProfile = null;
        image.Metadata.XmpProfile = null;
        image.Metadata.IccProfile = null;
        image.Metadata.IptcProfile = null;
    }
}
