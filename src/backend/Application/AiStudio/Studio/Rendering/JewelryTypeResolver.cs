using System.Collections.Frozen;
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

    // The planner's wire vocabulary, in schema order. ONE list drives both directions: the JSON-schema `enum`
    // the model is constrained to (via CreativePlannerContract) and the parser below. Split, they drift silently
    // — a schema label with no parser arm degrades to Unknown with no error anywhere.
    private static readonly (string Label, JewelryType Type)[] PlannerVocabulary =
    [
        ("ring", JewelryType.Ring),
        ("necklace", JewelryType.Necklace),
        ("earring", JewelryType.Earring),
        ("bracelet", JewelryType.Bracelet),
        ("set", JewelryType.Set),
        ("unknown", JewelryType.Unknown),
    ];

    /// <summary>The exact <c>jewelryType</c> label set the model may emit — fed straight into both providers'
    /// JSON schema. Order is preserved so the schema is byte-stable across restarts.</summary>
    public static readonly string[] PlannerLabels = [.. PlannerVocabulary.Select(v => v.Label)];

    private static readonly FrozenDictionary<string, JewelryType> ByPlannerLabel = PlannerVocabulary.ToFrozenDictionary(
        v => v.Label,
        v => v.Type,
        StringComparer.OrdinalIgnoreCase
    );

    /// <summary>Maps the planner's wire label (the JSON schema's jewelryType enum string) to the domain
    /// <see cref="JewelryType"/>. Any unrecognised or missing value degrades to <see cref="JewelryType.Unknown"/>
    /// so a bad model response never resolves to a wrong guess (unlike Enum.TryParse, which accepts numeric strings).</summary>
    public static JewelryType FromPlannerLabel(string? label) =>
        label is not null && ByPlannerLabel.TryGetValue(label.Trim(), out var type) ? type : JewelryType.Unknown;
}
