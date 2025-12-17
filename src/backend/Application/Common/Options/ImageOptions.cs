using System.ComponentModel.DataAnnotations;

namespace KuyumSmart.Application.Common.Options;

public class ImageOptions
{
    public const string SectionName = "ImageSettings";

    [Range(1, 20)]
    public int MaxImageCount { get; set; } = 5;

    [Range(1024 * 1024, 20 * 1024 * 1024)] // 1MB - 20MB
    public long MaxFileSizeBytes { get; set; } = 3 * 1024 * 1024; // 3MB default

    public string[] AllowedExtensions { get; set; } = [".jpg", ".jpeg", ".png", ".webp"];

    [Range(100, 10000)]
    public int MinResolution { get; set; } = 200;

    [Range(100, 10000)]
    public int MaxResolution { get; set; } = 8000;
}
