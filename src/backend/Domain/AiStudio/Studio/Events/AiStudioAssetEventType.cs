namespace KuyumSmart.Domain.AiStudio.Studio.Events;

/// <summary>
/// What happened to a generated variation — the raw signal behind the like-rate analytics
/// (plan: docs/superpowers/plans/2026-07-06-analytics-gift-credits.md). <see cref="Produced"/> rows are the
/// denominator ("how many images were born with this card/pose/scene"); the rest are the jeweler's implicit
/// votes. Values are persisted ints — never renumber.
/// </summary>
public enum AiStudioAssetEventType
{
    /// <summary>The variation was rendered and stored — one denominator row per image.</summary>
    Produced = 0,

    /// <summary>Explicit like (heart) toggled on.</summary>
    Favorited = 1,

    /// <summary>Explicit like toggled back off.</summary>
    Unfavorited = 2,

    /// <summary>Copied into a product's gallery — the strongest "this image sells my product" vote.</summary>
    LinkedToProduct = 3,

    /// <summary>Downloaded in any export size.</summary>
    Downloaded = 4,

    /// <summary>Chosen as the source of a paid Print/4K upscale — a vote backed by a credit.</summary>
    Upscaled = 5,

    /// <summary>Chosen as the source of an iterate-edit ("liked, but change one thing").</summary>
    EditSourced = 6,

    /// <summary>Chosen as the style source of a reproduce job ("generate in this style").</summary>
    ReproduceSourced = 7,

    /// <summary>Soft-deleted from the library — the negative vote.</summary>
    Deleted = 8,

    /// <summary>The jeweler flagged "product changed" — an analytics-only negative-fidelity signal (spec §10):
    /// NO free re-render (that was removed as abuse-prone); the jeweler re-generates at normal cost. Recorded
    /// only to measure how often/where the engine breaks the product, to improve it. Wired by the frontend
    /// result-card action in a later plan.</summary>
    ProductChanged = 9,
}
