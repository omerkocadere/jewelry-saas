using System.Text.Json;

namespace KuyumSmart.Application.AiStudio.Studio.Rendering;

/// <summary>
/// The scene "mood" behind one rendered variation — the five dimensions that genuinely define its look. The
/// composer serializes it into <c>AiStudioAsset.RecipeJson</c>; the recipe-reuse path ("generate in the style of
/// this image") parses it back and pins these exact dimensions onto a brand-new product. Structural axes (preset,
/// channel, framing, seasonal theme) are deliberately NOT stored: reproduction takes those from the new job so the
/// user keeps control of aspect ratio, shot type and preset while only the mood transfers. Being one shared type
/// for both serialize and parse keeps the stored shape and the reader in lockstep — a renamed field can't silently
/// break reproduction.
/// </summary>
/// <param name="SurfaceTone">Sampled surface tone — pinned on reproduction.</param>
/// <param name="Lighting">Sampled light direction — pinned on reproduction.</param>
/// <param name="DepthOfField">Sampled depth of field — pinned on reproduction.</param>
/// <param name="Palette">Sampled colour palette — pinned on reproduction.</param>
/// <param name="Effect">Sampled effect accent — pinned on reproduction.</param>
public sealed record RenderRecipe(
    string SurfaceTone,
    string Lighting,
    string DepthOfField,
    string Palette,
    string Effect
)
{
    // Web defaults = camelCase, matching the keys the asset rows already store.
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    /// <summary>
    /// Parses a stored <c>RecipeJson</c>. Returns null on null/blank/malformed/incomplete input so the reproduce
    /// path can safely fall back to fresh sampling rather than failing the whole render.
    /// </summary>
    public static RenderRecipe? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;
        try
        {
            // A structurally-valid but incomplete object ("{}" or a legacy/older-schema row missing keys)
            // deserializes to a NON-null record with null dimensions. Treat that as malformed too: returning it
            // would pin empty mood dimensions onto the prompt (degrading the reproduced image) and re-persist the
            // nulls on the new asset. Only a fully-populated recipe reproduces a look.
            var recipe = JsonSerializer.Deserialize<RenderRecipe>(json, JsonOptions);
            return IsComplete(recipe) ? recipe : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>True only when every mood dimension is present — the contract the reproduce path relies on.</summary>
    private static bool IsComplete(RenderRecipe? recipe) =>
        recipe is not null
        && !string.IsNullOrWhiteSpace(recipe.SurfaceTone)
        && !string.IsNullOrWhiteSpace(recipe.Lighting)
        && !string.IsNullOrWhiteSpace(recipe.DepthOfField)
        && !string.IsNullOrWhiteSpace(recipe.Palette)
        && !string.IsNullOrWhiteSpace(recipe.Effect);
}
