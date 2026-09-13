using System.Text.Json;
using KuyumSmart.Application.Common;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Application.AiStudio.Studio.Rendering;

/// <summary>
/// The stored "look" of one rendered variation (spec §11, Motor v2). The composer serializes it into
/// <c>AiStudioAsset.RecipeJson</c>; "generate in this style" parses it back and pins the same plan onto a new
/// product. Channel is NOT stored — reproduction takes it from the new job.
/// <para>Recipes written before 2026-09 also carry an <c>angle</c> field from the retired per-variation angle
/// budget. It is ignored on read (System.Text.Json skips unmapped members) and kept in the stored JSON as
/// history.</para>
/// </summary>
public sealed record RenderRecipe(string DirectionKey, CreativeScenePlan Plan, string? UserDirection)
{
    public string ToJson() => JsonSerializer.Serialize(this, JsonDefaults.Web);

    public static RenderRecipe? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;
        try
        {
            var recipe = JsonSerializer.Deserialize<RenderRecipe>(json, JsonDefaults.Web);
            return recipe is not null && !string.IsNullOrWhiteSpace(recipe.DirectionKey) ? recipe : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
