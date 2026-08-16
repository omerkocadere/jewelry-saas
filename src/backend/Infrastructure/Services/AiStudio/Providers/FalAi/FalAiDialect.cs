using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Infrastructure.Services.AiStudio.Providers.FalAi;

/// <summary>fal's queue handle: submitting returns the two URLs every later call needs, so the ticket carries
/// them rather than making the dialect rebuild them from an id.</summary>
public sealed record FalQueueTicket(string Id, string StatusUrl, string ResponseUrl) : QueueTicket(Id);

/// <summary>
/// The fal.ai wire dialect. fal is a queue API addressed BY MODEL PATH: <c>POST {BaseUrl}/{modelId}</c> returns
/// a status URL and a response URL, the status URL is polled until <c>COMPLETED</c>, and the result body is then
/// fetched from the response URL — two hops, unlike kie's single record read.
/// <para>
/// Everything about the render pipeline lives in <see cref="QueuedImageProvider"/>; this type only speaks fal.
/// </para>
/// </summary>
public sealed class FalAiDialect(HttpClient httpClient, IOptionsMonitor<AiStudioOptions> options) : IAiImageDialect
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private FalAiOptions Opts => options.CurrentValue.FalAi;

    public AiImageProviderKind Vendor => AiImageProviderKind.FalAi;

    public string EditModelFor(AiImageTier tier) => Opts.ModelForTier(tier);

    public string UpscaleModelId => Opts.UpscaleModelId;

    public string BackgroundRemovalModelId => Opts.BackgroundRemovalModelId;

    public object BuildBackgroundRemovalInput(string imageUrl) => new { image_url = imageUrl };

    public async Task<object> BuildUpscaleInputAsync(
        string imageUrl,
        SourceProbe probe,
        CancellationToken cancellationToken
    )
    {
        // SeedVR2 takes a free-form factor, so the configured print target is honoured exactly: probe the real
        // source size and scale from there rather than applying one blind multiplier to every render.
        var source = await probe(cancellationToken);
        var factor = UpscaleFactor.For(source.LongEdge, options.CurrentValue.Queue.UpscaleTargetLongEdge);

        return new
        {
            // The stored WebP variation goes up as-is, by URL — a pixel upscaler needs no PNG normalisation.
            image_url = imageUrl,
            upscale_mode = "factor",
            upscale_factor = Math.Round(factor, 2),
            output_format = "png", // lossless transport; re-encoded to the print-grade WebP by the caller
        };
    }

    public async Task<SubmitOutcome> SubmitAsync(string modelId, object input, CancellationToken cancellationToken)
    {
        using var request = Authorized(
            HttpMethod.Post,
            $"{Opts.BaseUrl.TrimEnd('/')}/{modelId}",
            JsonContent.Create(input, input.GetType(), options: JsonOptions)
        );
        using var response = await httpClient.SendAsync(request, cancellationToken);

        if (!response.IsSuccessStatusCode)
            return new SubmitOutcome.Rejected(
                (int)response.StatusCode,
                await VendorErrorBody.ReadAsync(response, cancellationToken),
                Classify(response.StatusCode)
            );

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        var statusUrl = doc.RootElement.GetProperty("status_url").GetString()!;
        var responseUrl = doc.RootElement.GetProperty("response_url").GetString()!;

        // fal's queue id is only used for logging here; the two URLs are the operative handle.
        var id = doc.RootElement.TryGetProperty("request_id", out var requestId)
            ? requestId.GetString() ?? statusUrl
            : statusUrl;

        return new SubmitOutcome.Queued(new FalQueueTicket(id, statusUrl, responseUrl));
    }

    public async Task<PollOutcome> PollAsync(QueueTicket ticket, CancellationToken cancellationToken)
    {
        var fal = (FalQueueTicket)ticket;

        using var request = Authorized(HttpMethod.Get, fal.StatusUrl);
        using var response = await httpClient.SendAsync(request, cancellationToken);

        // This used to have no else at all: any non-2xx status read was silently ignored and the loop simply
        // polled to the 180s timeout, so a 422 moderation refusal was reported as a timeout three minutes later
        // with the tenant's credits held the whole time. Classify instead — transient statuses keep polling,
        // definitive ones fail now with the real reason.
        if (!response.IsSuccessStatusCode)
            return IsDefinitivelyFinal(response.StatusCode)
                ? new PollOutcome.Failed(
                    $"http-{(int)response.StatusCode}",
                    await VendorErrorBody.ReadAsync(response, cancellationToken),
                    Classify(response.StatusCode)
                )
                : PollOutcome.Pending.Instance;

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        var state = doc.RootElement.TryGetProperty("status", out var s) ? s.GetString() : null;

        // IN_QUEUE / IN_PROGRESS — and anything undocumented — count as still running, so a future intermediate
        // state can never turn a healthy render into a hard failure.
        return state == "COMPLETED" ? await FetchResultAsync(fal, cancellationToken) : PollOutcome.Pending.Instance;
    }

    /// <summary>The second hop: fal keeps the result body behind its own URL once the request completes.</summary>
    private async Task<PollOutcome> FetchResultAsync(FalQueueTicket ticket, CancellationToken cancellationToken)
    {
        using var request = Authorized(HttpMethod.Get, ticket.ResponseUrl);
        using var response = await httpClient.SendAsync(request, cancellationToken);

        if (!response.IsSuccessStatusCode)
            return IsDefinitivelyFinal(response.StatusCode)
                ? new PollOutcome.Failed(
                    $"http-{(int)response.StatusCode}",
                    await VendorErrorBody.ReadAsync(response, cancellationToken),
                    Classify(response.StatusCode)
                )
                : PollOutcome.Pending.Instance;

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        return new PollOutcome.Completed(ExtractUrls(doc.RootElement));
    }

    /// <summary>fal answers in two shapes: edit models return an <c>images</c> ARRAY, while the single-purpose
    /// models (BiRefNet cutout, SeedVR2 upscale) return one <c>image</c> object.</summary>
    private static IReadOnlyList<string> ExtractUrls(JsonElement root)
    {
        if (
            root.TryGetProperty("images", out var images)
            && images.ValueKind == JsonValueKind.Array
        )
            return
            [
                .. images
                    .EnumerateArray()
                    .Select(image =>
                        image.TryGetProperty("url", out var url) ? url.GetString() : null
                    )
                    .OfType<string>()
                    .Where(url => url.Length > 0),
            ];

        return root.TryGetProperty("image", out var single)
            && single.TryGetProperty("url", out var singleUrl)
            && singleUrl.GetString() is { Length: > 0 } value
            ? [value]
            : [];
    }

    /// <summary>
    /// Sorts a submit rejection into who has to act. Historically every fal error status was simply retried once;
    /// that survives here as <see cref="RejectionKind.Transient"/>, minus the statuses whose retry is a
    /// guaranteed-identical second failure and a duplicate error log.
    /// <para>401/402/403 are the ACCOUNT's: no balance, revoked key, key not entitled to the model. They say
    /// nothing about the request, and the next request from any tenant meets the same wall.</para>
    /// </summary>
    private static RejectionKind Classify(HttpStatusCode status) =>
        status switch
        {
            HttpStatusCode.Unauthorized or HttpStatusCode.PaymentRequired or HttpStatusCode.Forbidden =>
                RejectionKind.Account,
            _ => IsDefinitivelyFinal(status) ? RejectionKind.Request : RejectionKind.Transient,
        };

    /// <summary>A status the vendor will answer identically however many times we ask: bad request, bad key,
    /// forbidden, missing, or rejected content. Everything else (429, 5xx, transport) is worth another look.</summary>
    private static bool IsDefinitivelyFinal(HttpStatusCode status) =>
        status
            is HttpStatusCode.BadRequest
                or HttpStatusCode.Unauthorized
                or HttpStatusCode.PaymentRequired
                or HttpStatusCode.Forbidden
                or HttpStatusCode.NotFound
                or HttpStatusCode.UnprocessableEntity;

    /// <summary>An HTTP request to the fal QUEUE API, carrying the API key. Auth lives per-request — never as a
    /// client default header — because the key is hot-reloadable from options, and a default header is fixed at
    /// client-construction time.</summary>
    private HttpRequestMessage Authorized(HttpMethod method, string url, HttpContent? content = null) =>
        new(method, url)
        {
            Content = content,
            Headers = { Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Key", Opts.ApiKey) },
        };

}
