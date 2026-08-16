using System.Text.Json;
using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Infrastructure.Services.AiStudio;

/// <summary>Turns the raw LLM result JSON (detected type + metal colour + plans) into a
/// <see cref="CreativeSetResult"/> carrying exactly VariationCount validated plans. The LLM is best-effort: any
/// failure (null, too few, a plan that fails validation) raises AiStudio.Render.ScenePlanningFailed by default,
/// and degrades to <see cref="FallbackScenePlanner"/> only when ThrowOnFailure is explicitly disabled — with
/// type/colour reported as <see cref="JewelryType.Unknown"/>/<see cref="MetalColour.Unknown"/> — so the render
/// never blocks. The client owns the HTTP call (Anthropic or OpenAI, config-selected — see
/// <see cref="IPlannerClient"/>); this class owns the contract (count + validation + enum mapping) and is
/// provider-agnostic.</summary>
public sealed class CreativeSetPlanner(IPlannerClient client, IOptionsMonitor<AiStudioOptions> options)
    : ICreativeSetPlanner
{
    public async Task<CreativeSetResult> PlanSetAsync(CreativeSetRequest request, CancellationToken cancellationToken)
    {
        var count = CreativePlannerContract.ClampCount(request.VariationCount);
        var throwOnFailure = options.CurrentValue.Planner.ThrowOnFailure;
        var json = await client.RequestPlansJsonAsync(request, cancellationToken);
        var payload = ParsePayload(json);
        if (payload?.Plans is null || payload.Plans.Length < count)
            return throwOnFailure
                ? throw new Background.AiStudioRenderException(
                    AiStudioErrors.ScenePlanningFailed,
                    "plan",
                    $"got {payload?.Plans?.Length ?? 0} plans, need {count}"
                )
                : Fallback(request);

        var accepted = new List<CreativeScenePlan>(count);
        string? firstRejection = null;
        foreach (var plan in payload.Plans)
        {
            if (accepted.Count == count) break;
            if (CreativeScenePlanValidator.TryAccept(plan, out var clean, out var reason)) accepted.Add(clean);
            else firstRejection ??= reason;
        }
        if (accepted.Count != count)
            return throwOnFailure
                ? throw new Background.AiStudioRenderException(
                    AiStudioErrors.ScenePlanningFailed,
                    "plan",
                    $"only {accepted.Count}/{count} plans passed validation; first rejection: {firstRejection}"
                )
                : Fallback(request);

        var type = JewelryTypeResolver.FromPlannerLabel(payload.JewelryType);
        var colour = MetalColourResolver.FromPlannerLabel(payload.MetalColour);
        return new CreativeSetResult(type, colour, accepted);
    }

    private static CreativeSetResult Fallback(CreativeSetRequest request) =>
        new(JewelryType.Unknown, MetalColour.Unknown, FallbackScenePlanner.Plan(request));

    private static PlannerPayload? ParsePayload(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<PlannerPayload>(json, JsonDefaults.Web); }
        catch (JsonException) { return null; }
    }

    private sealed record PlannerPayload(string? JewelryType, string? MetalColour, CreativeScenePlan[]? Plans);
}
