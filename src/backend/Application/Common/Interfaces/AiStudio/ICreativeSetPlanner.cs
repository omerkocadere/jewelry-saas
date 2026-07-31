using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Application.Common.Interfaces.AiStudio;

/// <summary>Plans a genuinely diverse set of scenes for one job in a single call (spec 2026-07-25). The planner
/// owns ONLY the creative layer (<see cref="CreativeScenePlan"/>); identity, angle and final-prompt assembly are
/// deterministic code. Implementations MUST return exactly <see cref="CreativeSetRequest.VariationCount"/> plans,
/// falling back internally so the render never blocks on the LLM.</summary>
public interface ICreativeSetPlanner
{
    Task<CreativeSetResult> PlanSetAsync(CreativeSetRequest request, CancellationToken cancellationToken);
}

/// <param name="SourceImageUrl">Presigned URL of the product source image — the planner sees it (vision) for a
/// product-appropriate plan and to detect the jewelry type + metal colour. Planning runs before background
/// removal, so this is the original upload, not the cutout.</param>
/// <param name="Direction">The chosen direction (sentence + avoid + surface mode). Its avoid list reaches the
/// planner so it plans WITHIN the direction's limits instead of proposing scenes the composer must later fight
/// to suppress.</param>
public sealed record CreativeSetRequest(
    string SourceImageUrl,
    DirectionBrief Direction,
    int VariationCount,
    string? UserDirection,
    AiStudioChannel Channel
);
