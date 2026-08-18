using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Infrastructure.Services.AiStudio.Providers.KieAi;

/// <summary>kie's queue handle: one opaque task id, read back through a single record endpoint.</summary>
public sealed record KieQueueTicket(string Id) : QueueTicket(Id);

/// <summary>
/// The kie.ai wire dialect. kie exposes ONE endpoint — <c>POST /api/v1/jobs/createTask</c> with the model as a
/// BODY field — and one read, <c>GET /api/v1/jobs/recordInfo?taskId=…</c>, which returns the terminal state and
/// the result together (no second fetch hop).
/// <para>
/// Three things about this API are easy to get wrong, all verified against the live service on 2026-08-15:
/// </para>
/// <list type="number">
///   <item><b>Errors arrive as HTTP 200.</b> A bad key answers <c>200</c> with <c>{"code":401,…}</c>, and an
///   invalid payload answers <c>200</c> with <c>{"code":500,…}</c>. <c>IsSuccessStatusCode</c> is therefore
///   meaningless here — the body's <c>code</c> is the real status, and every response has to be parsed.</item>
///   <item><b><c>resultJson</c> is a JSON STRING inside the JSON.</b> It has to be parsed a second time to reach
///   <c>{"resultUrls":[…]}</c>.</item>
///   <item><b><c>failCode</c>/<c>failMsg</c> are <c>null</c> on success</b>, not the empty strings the docs
///   show.</item>
/// </list>
/// </summary>
public sealed class KieAiDialect(HttpClient httpClient, IOptionsMonitor<AiStudioOptions> options) : IAiImageDialect
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>Topaz accepts only these multipliers, as STRINGS. The computed factor snaps to the nearest.</summary>
    private static readonly int[] TopazFactors = [1, 2, 4];

    private KieAiOptions Opts => options.CurrentValue.KieAi;

    public AiImageProviderKind Vendor => AiImageProviderKind.KieAi;

    public string EditModelFor(AiImageTier tier) => Opts.ModelForTier(tier);

    public string UpscaleModelId => Opts.UpscaleModelId;

    public string BackgroundRemovalModelId => Opts.BackgroundRemovalModelId;

    public object BuildBackgroundRemovalInput(string imageUrl) => new { image = imageUrl };

    public async Task<object> BuildUpscaleInputAsync(
        string imageUrl,
        SourceProbe probe,
        CancellationToken cancellationToken
    )
    {
        // Topaz takes a factor, so the probe is worth its one ranged GET — but only from a fixed set, so the
        // configured long-edge target is honoured as closely as the model allows rather than exactly.
        var source = await probe(cancellationToken);
        var wanted = UpscaleFactor.For(source.LongEdge, options.CurrentValue.Queue.UpscaleTargetLongEdge);
        var factor = TopazFactors.MinBy(candidate => Math.Abs(candidate - wanted));

        return new
        {
            image_url = imageUrl,
            upscale_factor = factor.ToString(System.Globalization.CultureInfo.InvariantCulture),
        };
    }

    public async Task<SubmitOutcome> SubmitAsync(string modelId, object input, CancellationToken cancellationToken)
    {
        // The model travels in the body, not the path — the single biggest shape difference from fal.
        var payload = new { model = modelId, input };

        using var request = Authorized(
            HttpMethod.Post,
            $"{Opts.BaseUrl.TrimEnd('/')}/api/v1/jobs/createTask",
            JsonContent.Create(payload, payload.GetType(), options: JsonOptions)
        );
        using var response = await httpClient.SendAsync(request, cancellationToken);

        // A transport-level failure is still possible even though kie prefers 200s, so check it first.
        if (!response.IsSuccessStatusCode)
            return new SubmitOutcome.Rejected(
                (int)response.StatusCode,
                await VendorErrorBody.ReadAsync(response, cancellationToken),
                ClassifyTransport(response.StatusCode)
            );

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        using var doc = ParseOrNull(body);
        if (doc is null)
            return new SubmitOutcome.Rejected(-1, VendorErrorBody.Clamp(body), RejectionKind.Request);

        var code = doc.RootElement.TryGetProperty("code", out var codeProp) ? codeProp.GetInt32() : -1;
        if (code != 200)
            return new SubmitOutcome.Rejected(code, VendorErrorBody.Clamp(body), ClassifyEnvelope(code));

        var taskId = doc
            .RootElement.GetProperty("data")
            .GetProperty("taskId")
            .GetString();

        return string.IsNullOrEmpty(taskId)
            ? new SubmitOutcome.Rejected(code, VendorErrorBody.Clamp(body), RejectionKind.Request)
            : new SubmitOutcome.Queued(new KieQueueTicket(taskId));
    }

    public async Task<PollOutcome> PollAsync(QueueTicket ticket, CancellationToken cancellationToken)
    {
        using var request = Authorized(
            HttpMethod.Get,
            $"{Opts.BaseUrl.TrimEnd('/')}/api/v1/jobs/recordInfo?taskId={Uri.EscapeDataString(ticket.Id)}"
        );
        using var response = await httpClient.SendAsync(request, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var kind = ClassifyTransport(response.StatusCode);
            return kind is RejectionKind.Transient
                ? PollOutcome.Pending.Instance
                : new PollOutcome.Failed(
                    $"http-{(int)response.StatusCode}",
                    await VendorErrorBody.ReadAsync(response, cancellationToken),
                    kind
                );
        }

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        using var doc = ParseOrNull(body);
        if (doc is null)
            return PollOutcome.Pending.Instance; // unreadable single read — try again rather than kill the render

        var code = doc.RootElement.TryGetProperty("code", out var codeProp) ? codeProp.GetInt32() : -1;
        if (code != 200 || !doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
        {
            // ClassifyEnvelope, NOT the transport rule: inside the envelope kie uses 500 for payload validation,
            // so treating it as "keep polling" burned the whole 180s window and then reported a rejected payload
            // as a timeout — the exact defect fixed on fal's status read.
            var kind = ClassifyEnvelope(code);
            return kind is RejectionKind.Transient
                ? PollOutcome.Pending.Instance
                : new PollOutcome.Failed($"code-{code}", VendorErrorBody.Clamp(body), kind);
        }

        var state = data.TryGetProperty("state", out var stateProp) ? stateProp.GetString() : null;

        // waiting / queuing / generating — and anything undocumented — count as still running, so a future
        // intermediate state can never turn a healthy render into a hard failure.
        return state switch
        {
            "success" => new PollOutcome.Completed(ExtractResultUrls(data), Credits(data)),
            "fail" => new PollOutcome.Failed(
                Text(data, "failCode") ?? "fail",
                Text(data, "failMsg") ?? "kie.ai reported the task as failed without a message."
            ),
            _ => PollOutcome.Pending.Instance,
        };
    }

    /// <summary>
    /// Sorts a TRANSPORT-level rejection (a real non-2xx from kie's edge) into who has to act. A genuine 5xx here
    /// is kie's own fault and worth another attempt — unlike the same number inside the envelope, see
    /// <see cref="ClassifyEnvelope"/>.
    /// </summary>
    private static RejectionKind ClassifyTransport(HttpStatusCode status) =>
        (int)status switch
        {
            401 or 402 => RejectionKind.Account,
            429 or >= 500 => RejectionKind.Transient,
            _ => RejectionKind.Request,
        };

    /// <summary>
    /// Sorts an ENVELOPE-level rejection — kie answers <c>200 OK</c> and puts the real verdict in the body's
    /// <c>code</c>. The number space looks like HTTP but does not mean the same thing, which is why this is not
    /// <see cref="ClassifyTransport"/>: <c>500</c> in the envelope is kie's PAYLOAD-VALIDATION code (a data URI in
    /// <c>image_urls</c> answers <c>{"code":500,"msg":"image_urls file type not supported"}</c>), so re-sending
    /// the identical body buys an identical failure and a duplicate error log. Only the rate limit is transient
    /// here (kie allows 20 new tasks per 10s per account).
    /// <para>401 and 402 are the shared ACCOUNT's, not this request's: a revoked key or an empty balance blocks
    /// the next job of every tenant until an operator acts.</para>
    /// </summary>
    private static RejectionKind ClassifyEnvelope(int code) =>
        code switch
        {
            401 or 402 => RejectionKind.Account,
            429 => RejectionKind.Transient,
            _ => RejectionKind.Request,
        };

    /// <summary>Unwraps the double-encoded <c>resultJson</c>: the record carries the results as a JSON STRING,
    /// which parses to <c>{"resultUrls":[…]}</c>. An unparseable or empty payload yields no urls, which the
    /// orchestrator reports as "completed with no image" rather than crashing the render.</summary>
    private static IReadOnlyList<string> ExtractResultUrls(JsonElement data)
    {
        if (Text(data, "resultJson") is not { Length: > 0 } resultJson)
            return [];

        using var inner = ParseOrNull(resultJson);
        if (inner is null || !inner.RootElement.TryGetProperty("resultUrls", out var urls))
            return [];

        return urls.ValueKind != JsonValueKind.Array
            ? []
            : [.. urls.EnumerateArray().Select(url => url.GetString()).OfType<string>().Where(url => url.Length > 0)];
    }

    private static string? Text(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>
    /// What kie actually billed for this task, from the record's <c>creditsConsumed</c>. Best-effort: a missing
    /// or non-numeric field yields null rather than failing a render that has already succeeded — this is an
    /// accounting fact, and losing it must never cost the jeweler their image.
    /// </summary>
    private static decimal? Credits(JsonElement data) =>
        data.TryGetProperty("creditsConsumed", out var value) && value.ValueKind == JsonValueKind.Number
        && value.TryGetDecimal(out var credits)
            ? credits
            : null;

    private static JsonDocument? ParseOrNull(string json)
    {
        try
        {
            return JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }


    /// <summary>A kie API request carrying the Bearer key. Per-request, not a client default: the key is
    /// hot-reloadable from options, and it must never ride along to a non-kie host.</summary>
    private HttpRequestMessage Authorized(HttpMethod method, string url, HttpContent? content = null) =>
        new(method, url)
        {
            Content = content,
            Headers =
            {
                Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", Opts.ApiKey),
            },
        };
}
