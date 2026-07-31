using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Application.AiStudio.Studio.Rendering;

/// <summary>The full planner output for a job: the vision-detected product facts (type + metal colour)
/// plus the validated creative plans. Identity/angle/prompt assembly stay deterministic downstream.
/// Type/colour are <see cref="JewelryType.Unknown"/> / <see cref="MetalColour.Unknown"/> when the model
/// didn't determine them or the planner fell back.</summary>
public sealed record CreativeSetResult(
    JewelryType JewelryType,
    MetalColour MetalColour,
    IReadOnlyList<CreativeScenePlan> Plans);
