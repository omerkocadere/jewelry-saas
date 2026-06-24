namespace KuyumSmart.Domain.AiStudio.Studio.Presets;

/// <summary>
/// How much empty margin the render should keep around the product. Loose leaves generous negative space
/// (good for social crops/overlays); Tight fills the frame (good for catalog thumbnails). Consumed by the
/// image provider (real fal.ai in S5) to bias composition; the stub records but does not act on it.
/// </summary>
public enum CropSafety
{
    Loose = 1,
    Balanced = 2,
    Tight = 3,
}
