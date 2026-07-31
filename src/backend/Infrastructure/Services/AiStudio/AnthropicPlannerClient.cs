using System.Net.Http.Json;
using System.Text.Json;
using KuyumSmart.Application.Common.Interfaces.AiStudio;

namespace KuyumSmart.Infrastructure.Services.AiStudio;

/// <summary>
/// Thin typed-HttpClient wrapper over the Anthropic Messages API (<c>POST /v1/messages</c>), used by
/// <see cref="CreativeSetPlanner"/> (when <c>AiStudioOptions.Planner.Provider</c> is <see cref="PlannerProvider.Anthropic"/>)
/// to obtain the raw creative-plan JSON for a job. Vision (the source product image — planning runs before
/// background removal, so the model sees the original upload, not the cutout) + a forced tool call
/// (<c>tools</c> + <c>tool_choice</c>) guarantee structured output — the model cannot answer with free text. The
/// client owns only the wire format; the orchestrator owns the count/validation contract. Fails soft by design:
/// any HTTP/parse/unexpected error is logged as a warning and returns null so the caller degrades to
/// <see cref="FallbackScenePlanner"/> — a render must never block on this call. The one exception is the
/// <c>AiStudio:Planner:ThrowOnFailure</c> diagnostic toggle, which rethrows with the real cause instead.
/// Not unit-tested for its full
/// request/response shape; <see cref="CreativeSetPlannerTests"/> covers the orchestrator against a stubbed
/// <see cref="IPlannerClient"/>, while <see cref="AnthropicPlannerClientTests"/> covers this client's fail-soft
/// timeout contract specifically.
/// </summary>
public sealed class AnthropicPlannerClient(
    HttpClient httpClient,
    IOptionsMonitor<AiStudioOptions> options,
    ILogger<AnthropicPlannerClient> logger
) : IPlannerClient
{
    private const string AnthropicVersion = "2023-06-01";
    private const string ToolName = "submit_scene_plans";

    private AnthropicOptions Opts => options.CurrentValue.Anthropic;

    public async Task<string?> RequestPlansJsonAsync(CreativeSetRequest request, CancellationToken cancellationToken)
    {
        var opts = Opts;
        var throwOnFailure = options.CurrentValue.Planner.ThrowOnFailure;
        if (string.IsNullOrWhiteSpace(opts.ApiKey))
        {
            if (throwOnFailure)
                throw new InvalidOperationException(
                    "Anthropic planner: no API key configured (AiStudio:Anthropic:ApiKey). Fallback is disabled "
                        + "(AiStudio:Planner:ThrowOnFailure=true). Set the key in src/backend/Api/.env and restart."
                );
            // Debug, not Warning: an unconfigured key is the expected steady state in dev/CI (fallback-safe by
            // design), not an incident — a Warning here would spam every single planning call.
            logger.LogDebug("AnthropicPlannerClient: no API key configured; the planner will fall back");
            return null;
        }

        var count = CreativePlannerContract.ClampCount(request.VariationCount);

        try
        {
            using var httpRequest = new HttpRequestMessage(HttpMethod.Post, $"{opts.BaseUrl.TrimEnd('/')}/v1/messages");
            httpRequest.Headers.Add("x-api-key", opts.ApiKey);
            httpRequest.Headers.Add("anthropic-version", AnthropicVersion);
            httpRequest.Content = JsonContent.Create(BuildRequestBody(request, count, opts));

            using var response = await httpClient.SendAsync(httpRequest, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
                logger.LogWarning(
                    "AnthropicPlannerClient: Anthropic API returned {StatusCode}: {Body}",
                    (int)response.StatusCode,
                    errorBody
                );
                if (throwOnFailure)
                    throw new InvalidOperationException(
                        $"Anthropic planner: API returned {(int)response.StatusCode}: {errorBody}"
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
            // error. Fail soft per the IPlannerClient contract: log and return null so the orchestrator
            // falls back rather than the render breaking.
            logger.LogWarning(ex, "AnthropicPlannerClient: request failed; the planner will fall back");
            if (throwOnFailure)
                throw new InvalidOperationException("Anthropic planner: request failed — see inner exception.", ex);
            return null;
        }
    }

    // Property names below are written literally (snake_case per the Anthropic wire format) and serialized with
    // JsonContent.Create's default options, which uses declared member names as-is — no naming-policy transform.
    private static object BuildRequestBody(CreativeSetRequest request, int count, AnthropicOptions opts) =>
        new
        {
            model = opts.Model,
            max_tokens = opts.MaxTokens,
            system = CreativePlannerContract.SystemPrompt,
            messages = new object[]
            {
                new
                {
                    role = "user",
                    content = new object[]
                    {
                        new { type = "image", source = new { type = "url", url = request.SourceImageUrl } },
                        new { type = "text", text = CreativePlannerContract.BuildUserInstruction(request, count) },
                    },
                },
            },
            tools = new object[] { BuildToolDefinition() },
            tool_choice = new { type = "tool", name = ToolName },
        };

    private static object BuildToolDefinition() =>
        new
        {
            name = ToolName,
            description = "Submits the planned creative scene set — one entry per variation.",
            input_schema = new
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
                        },
                    },
                },
                required = new[] { "jewelryType", "metalColour", "plans" },
            },
        };

    /// <summary>Walks the Messages API response for the forced <c>tool_use</c> block and returns its whole
    /// <c>input</c> object (<c>{jewelryType, metalColour, plans}</c>) as a raw JSON string, for the orchestrator
    /// (<c>CreativeSetPlanner</c>) to parse. Null if the shape is unexpected — e.g. the model didn't emit the
    /// forced tool call.</summary>
    private static string? ExtractResultJson(JsonDocument doc)
    {
        if (!doc.RootElement.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array)
            return null;

        foreach (var block in content.EnumerateArray())
        {
            if (!block.TryGetProperty("type", out var type) || type.GetString() != "tool_use") continue;
            if (!block.TryGetProperty("name", out var name) || name.GetString() != ToolName) continue;
            if (!block.TryGetProperty("input", out var input)) continue;

            return input.GetRawText();
        }

        return null;
    }
}
