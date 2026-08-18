using System.ComponentModel.DataAnnotations;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Application.Common.Options;

/// <summary>
/// Request-shaping policy for a NEW AI Studio render — what the CLIENT may ask for (user decision,
/// 2026-08-17). Execution policy for the render itself lives in the Infrastructure
/// <c>AiStudioOptions</c> tree, beside the vendor settings the runner reads. The ceiling
/// (<see cref="AiStudioChannels.MaxVariationsPerJob"/>) is a technical limit and stays a Domain constant —
/// the planner can only compose that many distinct scenes. The FLOOR is a product judgement, which is why it
/// is configuration: a single AI render is a coin flip, and a jeweler whose one image misses concludes "this
/// tool doesn't work" rather than "this frame missed". Two frames make it a choice instead of a verdict.
/// <para>
/// Configurable rather than a second constant so development can still render one variation per job while
/// production holds the floor at two — the deployed environments simply inherit the base value.
/// </para>
/// Lives in Application (not the Infrastructure <c>AiStudioOptions</c> tree) because
/// <c>CreateAiStudioJobCommandValidator</c> consumes it, and Application cannot reference Infrastructure —
/// the same reason <see cref="WelcomeCreditOptions"/> sits here.
/// </summary>
public sealed class AiStudioRenderOptions
{
    public const string SectionName = "AiStudio:Render";

    /// <summary>Fewest variations a new render job may request. Enforced by the create validator and served to
    /// the client through the render catalog, so the picker can never offer a count the server would reject.</summary>
    [Range(1, AiStudioChannels.MaxVariationsPerJob)]
    public int MinVariationsPerJob { get; init; } = 2;
}
