namespace KuyumSmart.Domain.AiStudio.Studio;

/// <summary>The metal's visual colour family (hue), used to lock the product's metal against drift
/// during rendering. Hue families, not alloys: white gold, platinum and silver are visually
/// indistinguishable in a photo, so they share <see cref="WhiteGold"/>. <see cref="Unknown"/> composes
/// with generic wording, never a wrong guess. Deliberately not persisted — it describes the actual
/// product and is recomputed per fresh render (reproduce uses <see cref="Unknown"/>).</summary>
public enum MetalColour
{
    Unknown = 0,
    YellowGold = 1,
    WhiteGold = 2, // white gold / platinum / silver — one silvery-white hue
    RoseGold = 3,
    TwoTone = 4,
    Other = 5,
}
