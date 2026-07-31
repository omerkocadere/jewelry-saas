using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Application.Common.Interfaces.AiStudio;

namespace KuyumSmart.Infrastructure.Services.AiStudio;

/// <summary>Deterministic safety net when the LLM planner is unavailable (error/timeout). NOT the main engine:
/// a few safe, direction-AGNOSTIC structural compositions — the mood still comes from the composer's
/// DirectionSentence, so these never contradict the chosen direction. Distinct compositions keep the set from
/// collapsing to one frame.</summary>
public static class FallbackScenePlanner
{
    // One safe plan per variation slot, so the set never has to reuse a composition.
    private static readonly CreativeScenePlan[] Safe =
    [
        new("clean presentation", "a simple believable surface", "close and product-dominant", "soft even light", "neutral premium tones", "no competing props"),
        new("styled arrangement", "a complementary surface", "wider with generous negative space", "soft directional light", "harmonious tones", "one restrained supporting prop"),
        new("atmospheric mood", "a reflective surface", "asymmetric and cinematic", "controlled points of light", "rich balanced tones", "minimal atmospheric props"),
        new("graphic statement", "a bold seamless surface", "central and graphic", "clean directional highlights", "confident tonal contrast", "no props"),
    ];

    public static CreativeScenePlan[] Plan(CreativeSetRequest request) =>
        [.. Safe.Take(Math.Clamp(request.VariationCount, 1, Safe.Length))];
}
