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
    // ============================================================
    // Configuration
    // ============================================================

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

    // ============================================================
    // Public ingest pipeline
    // ============================================================

    /// <summary>
    /// The shared ingest prelude every upload path runs, in the ONE correct order: header-only validation
    /// (<see cref="ValidateAsync"/>), full pixel decode with the hardened <see cref="DecodeOptions"/>, then
    /// <see cref="NormalizeInPlace"/> (EXIF rotation must be baked before the profile is stripped). Keeping the
    /// sequence here means the product and AI Studio ingestion paths can never drift in what they accept or how
    /// they normalize. Returns the decoded, normalized image (caller owns and disposes it) or the validation
    /// <see cref="Error"/>. Decode exceptions propagate unchanged, so each caller keeps its own boundary
    /// (e.g. <c>UnknownImageFormatException</c> mapping).
    /// </summary>
    public static Task<Result<Image>> LoadNormalizedAsync(
        Stream source,
        ImageOptions options,
        CancellationToken cancellationToken
    ) => LoadNormalizedAsync(source, options, options.MinResolution, cancellationToken);

    /// <summary>
    /// <see cref="LoadNormalizedAsync(Stream, ImageOptions, CancellationToken)"/> with its own floor on the
    /// shorter side — for an upload whose smallest honest size is not a product photo's.
    /// </summary>
    /// <param name="minResolution">
    /// The fewest pixels either side may have. A tenant logo passes 1: a sign is a strip, and 600 by 120 is an
    /// ordinary logo that the photo floor would refuse. Every other limit — the format, the file size, the
    /// ceiling — still comes from <paramref name="options"/>.
    /// </param>
    public static async Task<Result<Image>> LoadNormalizedAsync(
        Stream source,
        ImageOptions options,
        int minResolution,
        CancellationToken cancellationToken
    )
    {
        var validationError = await ValidateAsync(source, options, minResolution);
        if (validationError is not null)
            return Result.Failure<Image>(validationError);

        var image = await Image.LoadAsync(DecodeOptions, source, cancellationToken);
        NormalizeInPlace(image);
        return Result.Success(image);
    }

    // ============================================================
    // Validation (header-only, no pixel decode)
    // ============================================================

    /// <summary>
    /// Validates format and dimensions against <paramref name="options"/> and <paramref name="minResolution"/> without decoding pixel data
    /// (header/identify only). Returns a specific <see cref="Error"/> on failure, or <c>null</c> on success.
    /// Requires a seekable stream and leaves it positioned at 0.
    /// </summary>
    private static async Task<Error?> ValidateAsync(Stream stream, ImageOptions options, int minResolution)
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

        if (info.Width < minResolution || info.Height < minResolution)
            return ImageErrors.ResolutionTooLow(minResolution);

        if (info.Width > options.MaxResolution || info.Height > options.MaxResolution)
            return ImageErrors.ResolutionTooHigh(options.MaxResolution);

        return null;
    }

    // ============================================================
    // Normalization (post-decode)
    // ============================================================

    /// <summary>
    /// Bakes EXIF orientation into the pixel data (mobile cameras encode rotation in metadata) BEFORE stripping
    /// all embedded metadata profiles (privacy: GPS/camera/author/IPTC — also shrinks output). Order matters:
    /// stripping first would lose the rotation the bake step needs.
    /// </summary>
    private static void NormalizeInPlace(Image image)
    {
        image.Mutate(x => x.AutoOrient());
        image.Metadata.ExifProfile = null;
        image.Metadata.XmpProfile = null;
        image.Metadata.IccProfile = null;
        image.Metadata.IptcProfile = null;
    }
}
