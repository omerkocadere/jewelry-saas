using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.AiStudio.Studio.Directions;

namespace KuyumSmart.Tests.AiStudio;

/// <summary>Shared fixtures for the AI Studio planner tests. Four test classes used to keep their own private
/// <c>CreativeSetRequest</c> factory, so every new field on the request meant the same one-line edit in four
/// files — exactly the churn <see cref="DirectionBrief"/> exists to stop.</summary>
internal static class AiStudioTestData
{
    /// <summary>A representative direction: a real world sentence, a non-empty avoid list (so the avoid clause is
    /// actually exercised), and the default grounded surface at the default balanced scale.</summary>
    public static DirectionBrief Direction(
        SurfaceMode surface = SurfaceMode.Grounded,
        SubjectScale scale = SubjectScale.Balanced
    ) => new("gift-celebration", "a festive setting", "cheap props", surface, scale);

    public static CreativeSetRequest SetRequest(int count = 4, string? userDirection = null) =>
        new("https://x/y.webp", Direction(), count, userDirection, AiStudioChannel.Square);
}
