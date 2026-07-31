using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using KuyumSmart.Application.Common.Interfaces.AiStudio;

namespace KuyumSmart.Infrastructure.Services.AiStudio;

/// <summary>
/// Thin typed-HttpClient wrapper over the OpenAI Chat Completions API (<c>POST /v1/chat/completions</c>), used by
/// <see cref="CreativeSetPlanner"/> (when <c>AiStudioOptions.Planner.Provider</c> is <see cref="PlannerProvider.OpenAi"/>)
/// to obtain the raw creative-plan JSON for a job. Vision (the source product image, as an <c>image_url</c>
/// content part — planning runs before background removal, so the model sees the original upload, not the cutout)
/// + a strict JSON-schema <c>response_format</c> guarantee structured output — the model cannot
/// answer with free text. The client owns only the wire format; the orchestrator owns the count/validation
/// contract. Fails soft by design: any HTTP/parse/unexpected error is logged as a warning and returns null so the
/// caller degrades to <see cref="FallbackScenePlanner"/> — a render must never block on this call. The one
/// exception is the <c>AiStudio:Planner:ThrowOnFailure</c> diagnostic toggle, which rethrows with the real cause
/// instead. Not
/// unit-tested for its full request/response shape beyond the fail-soft timeout contract; see
/// <see cref="OpenAiPlannerClientTests"/>.
/// </summary>
public sealed class OpenAiPlannerClient(
    HttpClient httpClient,
    IOptionsMonitor<AiStudioOptions> options,
    ILogger<OpenAiPlannerClient> logger
) : IPlannerClient
{
    private const string SchemaName = "creative_scene_plans";

    private OpenAiOptions Opts => options.CurrentValue.OpenAi;

    public async Task<string?> RequestPlansJsonAsync(CreativeSetRequest request, CancellationToken cancellationToken)
    {
        var opts = Opts;
        var throwOnFailure = options.CurrentValue.Planner.ThrowOnFailure;
        if (string.IsNullOrWhiteSpace(opts.ApiKey))
        {
            if (throwOnFailure)
                throw new InvalidOperationException(
                    "OpenAI planner: no API key configured (AiStudio:OpenAi:ApiKey). Fallback is disabled "
                        + "(AiStudio:Planner:ThrowOnFailure=true). Set the key in src/backend/Api/.env and restart."
                );
            // Debug, not Warning: an unconfigured key is the expected steady state in dev/CI (fallback-safe by
            // design), not an incident — a Warning here would spam every single planning call.
            logger.LogDebug("OpenAiPlannerClient: no API key configured; the planner will fall back");
            return null;
        }

        var count = CreativePlannerContract.ClampCount(request.VariationCount);

        try
        {
            using var httpRequest = new HttpRequestMessage(
                HttpMethod.Post,
                $"{opts.BaseUrl.TrimEnd('/')}/v1/chat/completions"
            );
            httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", opts.ApiKey);
            httpRequest.Content = JsonContent.Create(BuildRequestBody(request, count, opts));

            using var response = await httpClient.SendAsync(httpRequest, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
                logger.LogWarning(
                    "OpenAiPlannerClient: OpenAI API returned {StatusCode}: {Body}",
                    (int)response.StatusCode,
                    errorBody
                );
                if (throwOnFailure)
                    throw new InvalidOperationException(
                        $"OpenAI planner: API returned {(int)response.StatusCode}: {errorBody}"
                    );
                return null;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            return ExtractResultJson(doc);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Genuine caller-driven cancellation (e.g. the render job itself was cancelled) — propagate; this is
            // not a planner failure to fall back from.
            throw;
        }
        catch (Exception ex)
        {
            // Covers HttpClient.Timeout (throws TaskCanceledException, an OperationCanceledException — NOT the
            // caller's token, so it must land here, not skip the catch) plus any other HTTP/parse/unexpected
            // error. Fail soft per the IPlannerClient contract: log and return null so the orchestrator falls
            // back rather than the render breaking.
            logger.LogWarning(ex, "OpenAiPlannerClient: request failed; the planner will fall back");
            if (throwOnFailure)
                throw new InvalidOperationException("OpenAI planner: request failed — see inner exception.", ex);
            return null;
        }
    }

    // Property names below are written literally (snake_case per the OpenAI wire format) and serialized with
    // JsonContent.Create's default options, which uses declared member names as-is — no naming-policy transform.
    private static object BuildRequestBody(CreativeSetRequest request, int count, OpenAiOptions opts)
    {
        var body = new Dictionary<string, object>
        {
            ["model"] = opts.Model,
            ["max_completion_tokens"] = opts.MaxTokens,
            ["messages"] = new object[]
            {
                new { role = "system", content = CreativePlannerContract.SystemPrompt },
                new
                {
                    role = "user",
                    content = new object[]
                    {
                        new { type = "text", text = CreativePlannerContract.BuildUserInstruction(request, count) },
                        new { type = "image_url", image_url = new { url = request.SourceImageUrl } },
                    },
                },
            },
            ["response_format"] = BuildResponseFormat(),
        };

        // gpt-5* models expect a bounded reasoning_effort for a bounded task like this; non-gpt-5 models
        // (e.g. gpt-4.1-mini) reject the parameter outright, so it must be omitted for them.
        if (opts.Model.StartsWith("gpt-5", StringComparison.OrdinalIgnoreCase))
            body["reasoning_effort"] = opts.ReasoningEffort;

        return body;
    }

    private static object BuildResponseFormat() =>
        new
        {
            type = "json_schema",
            json_schema = new
            {
                name = SchemaName,
                strict = true,
                schema = new
                {
                    type = "object",
                    properties = new
                    {
                        jewelryType = new { type = "string", @enum = CreativePlannerContract.JewelryTypes },
                        metalColour = new { type = "string", @enum = CreativePlannerContract.MetalColours },
                        plans = new
                        {
                            type = "array",
                            items = new
                            {
                                type = "object",
                                properties = CreativePlannerContract.PlanProperties,
                                required = CreativePlannerContract.PlanFields,
                                additionalProperties = false,
                            },
                        },
                    },
                    required = new[] { "jewelryType", "metalColour", "plans" },
                    additionalProperties = false,
                },
            },
        };

    /// <summary>Walks the Chat Completions response for <c>choices[0].message.content</c> — a JSON string
    /// matching the strict schema (<c>{jewelryType, metalColour, plans}</c>) — and returns it verbatim for the
    /// orchestrator (<c>CreativeSetPlanner</c>) to parse. Null if the shape is unexpected.</summary>
    private static string? ExtractResultJson(JsonDocument doc)
    {
        if (!doc.RootElement.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array)
            return null;
        var firstChoice = choices.EnumerateArray().FirstOrDefault();
        if (firstChoice.ValueKind != JsonValueKind.Object)
            return null;
        if (!firstChoice.TryGetProperty("message", out var message))
            return null;
        if (!message.TryGetProperty("content", out var contentElement))
            return null;
        if (contentElement.ValueKind != JsonValueKind.String)
            return null;
        var content = contentElement.GetString();
        return string.IsNullOrWhiteSpace(content) ? null : content;
    }
}
