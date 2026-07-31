using System.Text.Json;
using KuyumSmart.Application.Common;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Application.AiStudio.Studio.Rendering;

/// <summary>
/// The stored "look" of one rendered variation (spec §11, Motor v2). The composer serializes it into
/// <c>AiStudioAsset.RecipeJson</c>; "generate in this style" parses it back and pins the same plan + angle onto a
/// new product. Channel is NOT stored — reproduction takes it from the new job.
/// </summary>
public sealed record RenderRecipe(string DirectionKey, CreativeScenePlan Plan, AngleFreedom Angle, string? UserDirection)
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
