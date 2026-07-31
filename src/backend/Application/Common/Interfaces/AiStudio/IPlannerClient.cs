namespace KuyumSmart.Application.Common.Interfaces.AiStudio;

/// <summary>Thin HTTP seam over a vision-LLM provider (Anthropic Messages API or OpenAI Chat Completions API) for
/// <see cref="ICreativeSetPlanner"/>. Owns only the request/response wire format for its provider — the
/// orchestrator (<c>CreativeSetPlanner</c>) owns the count/validation contract and is provider-agnostic. Which
/// implementation is active is a config switch (<c>AiStudioOptions.Planner.Provider</c>), letting A/B comparison
/// of image quality across providers. Implementations MUST fail soft: any HTTP, parse, or unexpected error is
/// logged and returns null so the caller can degrade to the deterministic fallback rather than blocking the
/// render.</summary>
public interface IPlannerClient
{
    /// <summary>Requests <see cref="CreativeSetRequest.VariationCount"/> creative scene plans from the model, plus
    /// the model's detected jewelry type and metal colour. Returns the raw JSON of the WHOLE result object
    /// (<c>{jewelryType, metalColour, plans}</c>), parseable by the orchestrator (<c>CreativeSetPlanner</c>), or
    /// null on any failure.</summary>
    Task<string?> RequestPlansJsonAsync(CreativeSetRequest request, CancellationToken cancellationToken);
}
