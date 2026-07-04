using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Application.AiStudio.Studio.Rendering;

/// <summary>
/// Maps a product's category to a <see cref="JewelryType"/> — the FREE detection path for renders started from
/// an existing product (the jeweler's own category already says what the piece is). <see cref="Category"/> is a
/// fixed, platform-seeded catalog (<c>CategorySeeder</c>) with no tenant-facing create/edit feature, so this is
/// a closed switch over its stable <see cref="Category.Code"/> values — not fuzzy text matching against the
/// display <see cref="Category.Name"/>, which is needlessly fragile (casing, wording, localization) against a
/// catalog this small and fixed. An unrecognized code safely falls back to <see cref="JewelryType.Unknown"/>
/// (type-neutral prompt), never a wrong guess. Consumed by the product-path entry
/// (<see cref="CreateAiStudioJobCommand"/>); the upload path uses the user hint or the optional VLM classifier
/// instead.
/// </summary>
public static class JewelryTypeResolver
{
    /// <summary>Resolves a category code to a jewelry type; Unknown for any code with no single matching shape
    /// (e.g. PRL/Pırlanta — diamond jewelry spans every type) or one outside the current catalog.</summary>
    public static JewelryType FromCategoryCode(string? categoryCode) =>
        categoryCode switch
        {
            "YZK" or "ALY" => JewelryType.Ring, // Yüzük, Alyans
            "KLY" or "ZNC" or "KLU" => JewelryType.Necklace, // Kolye, Zincir, Kolye Ucu
            "KPE" => JewelryType.Earring, // Küpe
            "BLZ" or "BLK" or "KLP" => JewelryType.Bracelet, // Bilezik, Bileklik, Kelepçe
            "SET" => JewelryType.Set, // Set
            _ => JewelryType.Unknown,
        };
}
