namespace KuyumSmart.Domain.AiStudio.Studio;

/// <summary>
/// Download size presets for a rendered variation. Resizing is free (0 credits): the stored WebP is
/// re-encoded to fit within the format's longest-side bound (aspect ratio preserved, no crop).
/// <see cref="Original"/> returns the stored asset untouched. The pixel bounds live in the export handler.
/// </summary>
public enum AiStudioExportFormat
{
    Original = 0,
    Web2048 = 1,
    Web1024 = 2,
    Social1080 = 3,
    Preview512 = 4,
    Thumbnail256 = 5,
}
