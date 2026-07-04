using System.Text.Json;
using KuyumSmart.Application.Common;

namespace KuyumSmart.Application.AiStudio.Studio.Rendering;

/// <summary>
/// The full stored "look" of one rendered variation (playbook §5.6, Nightjar Recipe pattern). The composer
/// serializes it into <c>AiStudioAsset.RecipeJson</c>; recipe-reuse ("generate in the style of this image")
/// parses it back and pins these dimensions onto a brand-new product. Channel and role are deliberately NOT
/// stored: reproduction takes those from the new job, so the user keeps aspect/role control; preset and channel
/// already live in the asset's own columns.
/// </summary>
/// <param name="Scene">The scene/preset key this look came from — self-describing provenance.</param>
/// <param name="Placement">How the product sits in the scene (type-aware presentation sentence) — pinned on reproduce.</param>
/// <param name="Lighting">The scene's light description — pinned on reproduce.</param>
/// <param name="Palette">Concrete colour palette — pinned on reproduce.</param>
/// <param name="Props">Concrete styling/prop draw — pinned on reproduce.</param>
/// <param name="UserDirection">The jeweler's free-text direction folded into the look; pinned on reproduce
/// unless the new job supplies its own. Null when none was given.</param>
public sealed record RenderRecipe(
    string Scene,
    string Placement,
    string Lighting,
    string Palette,
    string Props,
    string? UserDirection
)
{
    public string ToJson() => JsonSerializer.Serialize(this, JsonDefaults.Web);

    /// <summary>
    /// Parses a stored <c>RecipeJson</c>. Returns null on null/blank/malformed/incomplete input so the reproduce
    /// path falls back to fresh sampling rather than failing the render or pinning empty dimensions.
    /// </summary>
    public static RenderRecipe? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;
        try
        {
            var recipe = JsonSerializer.Deserialize<RenderRecipe>(json, JsonDefaults.Web);
            return recipe is not null && IsComplete(recipe) ? recipe : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Every look-defining dimension must be present; <see cref="Props"/> may legitimately be empty
    /// (prop-free scenes).</summary>
    private static bool IsComplete(RenderRecipe r) =>
        !string.IsNullOrWhiteSpace(r.Scene)
        && !string.IsNullOrWhiteSpace(r.Placement)
        && !string.IsNullOrWhiteSpace(r.Lighting)
        && !string.IsNullOrWhiteSpace(r.Palette);
}
