using System.Text.Json;
using KuyumSmart.Application.Common;

namespace KuyumSmart.Application.AiStudio.Studio.Rendering;

/// <summary>The creative layer of one variation — what the CreativeSetPlanner (an LLM) is allowed to decide.
/// Deliberately excludes identity, angle and the final prompt (those are deterministic code). Storable and
/// validatable; "generate in this style" reuses it and the composer recompiles the prompt for the new product.</summary>
public sealed record CreativeScenePlan(
    string Concept,
    string Surface,
    string Composition,
    string Lighting,
    string ColorRelation,
    string PropApproach)
{
    public string ToJson() => JsonSerializer.Serialize(this, JsonDefaults.Web);

    public static CreativeScenePlan? FromJson(string? json) => Parse<CreativeScenePlan>(json);

    public static CreativeScenePlan[]? ArrayFromJson(string? json) => Parse<CreativeScenePlan[]>(json);

    private static T? Parse<T>(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return default;
        try { return JsonSerializer.Deserialize<T>(json, JsonDefaults.Web); }
        catch (JsonException) { return default; }
    }
}
