using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Infrastructure.Services.Common;
using KuyumSmart.Infrastructure.Services.Images;
using SixLabors.ImageSharp;

namespace KuyumSmart.Infrastructure.Services.AiStudio;

/// <summary>
/// Real fal.ai provider behind <see cref="IAiImageProvider"/>. The concrete background-removal and image-edit
/// models are NOT hard-coded here — they are resolved from <see cref="AiStudioOptions"/> (the edit model per
/// quality tier), keeping the pipeline model-agnostic. fal.ai is a queue-based, URL-in/URL-out API: URL inputs
/// (stored objects) pass straight through — fal downloads them itself — and only in-memory inputs (the cleaned
/// cutout) are inlined as base64 data URIs (a model that rejects WebP gets its URL inputs PNG-normalised first —
/// see <see cref="IFalEditModel.AcceptsWebpInput"/>); the provider submits to the queue, polls until the request
/// completes, downloads the produced image, and re-encodes it to WebP so the storage contract (variations
/// stored as <c>image/webp</c>) holds. The API key rides on QUEUE requests only (per-request header, never a
/// client default): presigned S3 URLs reject requests carrying an extra <c>Authorization</c> header, and the
/// key must not leak to non-fal hosts. Selected via <c>AiStudio:Provider=FalAi</c>; otherwise
/// <see cref="StubAiImageProvider"/> is used.
/// </summary>
public sealed partial class FalAiImageProvider(
    HttpClient httpClient,
    IOptionsMonitor<AiStudioOptions> options,
    FalEditModelResolver editModels,
    TimeProvider timeProvider,
    ILogger<FalAiImageProvider> logger
) : IAiImageProvider
{
    // ============================================================
    // Fields & constants
    // ============================================================

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>Submit attempts per fal call: the initial POST plus ONE silent retry, taken only when fal answered
    /// with an error status (a definitive rejection — never queued, nothing billed, so re-submitting is
    /// double-billing-safe). A thrown POST is ambiguous and gets no retry (§12 guard).</summary>
    private const int MaxSubmitAttempts = 2;

    /// <summary>First bytes fetched to identify a remote image's dimensions. Every format we store (our own
    /// WebP encodes) carries its size in the first chunk headers, so 64 KB is generous headroom.</summary>
    private const int HeaderProbeBytes = 64 * 1024;

    // Read live, never cached in a field: IOptionsMonitor.CurrentValue reflects the latest appsettings.json after a
    // hot-reload, so model ids, poll timings and safety tolerance can be tuned without restarting the app. Each
    // operation captures a single snapshot at its start (var opts = Opts) for a consistent view across its lifetime
    // — a config change mid-render won't apply a half-old/half-new value to that in-flight request.
    private FalAiOptions Opts => options.CurrentValue.FalAi;

    // ============================================================
    // Public API
    // ============================================================

    public async Task<Result<Stream>> RemoveBackgroundAsync(string imageUrl, CancellationToken cancellationToken)
    {
        const string step = "background-removal";
        var opts = Opts;

        // A/B-1 (direct-edit vs cutout, playbook §2): with SkipBackgroundRemoval the BiRefNet call is skipped and
        // the "cleaned" product is simply the source downloaded and PNG-normalised — the rest of the pipeline is
        // untouched, so flipping the flag runs the exact same job both ways for a fair comparison.
        if (opts.SkipBackgroundRemoval)
            return await DownloadAndReencodeAsync(imageUrl, "(direct-edit)", step, EncodePngAsync, cancellationToken);

        var result = await SubmitAndAwaitAsync(
            opts.BackgroundRemovalModelId,
            new { image_url = imageUrl },
            step,
            cancellationToken
        );
        if (result.IsFailure)
            return Result.Failure<Stream>(result.Error);

        using var doc = result.Value;
        // BiRefNet returns a single { image: { url } }.
        if (SingleImageUrl(doc) is not { } url)
            return Result.Failure<Stream>(AiStudioErrors.ProviderReturnedNoImage(step));

        // PNG, not WebP: this cleaned cutout's only consumer is the edit model (as an image_urls input), and PNG is
        // the one input format EVERY fal edit model accepts while preserving the alpha channel from background
        // removal. MAI-Image-2.5 rejects a WebP input with a misleading 422 "could not process… prompt" (the failure
        // is the image, mis-reported on the prompt field); Nano Banana tolerates WebP, so the shared fal-input format
        // must be the strict superset — PNG. Lossless also avoids a needless lossy hop before the render.
        return await DownloadAndReencodeAsync(
            url,
            opts.BackgroundRemovalModelId,
            step,
            EncodePngAsync,
            cancellationToken
        );
    }

    public async Task<IReadOnlyList<Result<Stream>>> GenerateVariationsAsync(
        IReadOnlyList<ProviderImageInput> imageInputs,
        IReadOnlyList<RenderSpec> specs,
        CancellationToken cancellationToken
    )
    {
        const string step = "render";

        if (specs.Count == 0)
            return [];

        // The model id is resolved once by the runner and identical across specs, so pick the per-model request
        // profile up front: an unsupported / misconfigured model id fails fast here — before any base64 encode or
        // fal round-trip — with a clear log, instead of shaping a wrong body and getting a remote 422.
        var editModel = editModels.Resolve(specs[0].ModelId);
        if (editModel is null)
        {
            LogUnsupportedModel(specs[0].ModelId, step);
            var error = AiStudioErrors.ProviderRequestFailed(step);
            return [.. specs.Select(_ => Result.Failure<Stream>(error))];
        }

        // Resolve every input once → one shared image_urls array reused across variations (each with its own
        // prompt/seed). URL inputs (stored objects — an edit's source asset) pass through untouched: fal
        // downloads them itself, so the bytes never travel through this server. Only in-memory inputs (the
        // cleaned cutout, which exists nowhere but here) are inlined as base64 data URIs.
        var imageRefs = new List<string>(imageInputs.Count);
        foreach (var input in imageInputs)
        {
            switch (input)
            {
                case ProviderImageInput.Url(var url) when editModel.AcceptsWebpInput:
                    imageRefs.Add(url);
                    break;

                case ProviderImageInput.Url(var url):
                    // Stored objects are always WebP (storage contract), and this model rejects WebP inputs —
                    // so the URL fast path would 422. Pay the one-time download here and hand the model a
                    // lossless PNG data URI instead. Revisit the always-WebP assumption if the storage
                    // contract ever admits another format.
                    var normalized = await DownloadAndReencodeAsync(
                        url,
                        specs[0].ModelId,
                        step,
                        EncodePngAsync,
                        cancellationToken
                    );
                    if (normalized.IsFailure)
                        return [.. specs.Select(_ => Result.Failure<Stream>(normalized.Error))];
                    await using (var png = normalized.Value)
                        imageRefs.Add(await ToDataUriAsync(png, "image/png", cancellationToken));
                    break;

                case ProviderImageInput.InMemory(var stream, var mimeType):
                    imageRefs.Add(await ToDataUriAsync(stream, mimeType, cancellationToken));
                    break;
            }
        }

        // Render every variation CONCURRENTLY: each is an independent fal queue round-trip (submit + poll, tens of
        // seconds) that shares only the read-only imageRefs, so a 4-up finishes in roughly one render's wall-time
        // instead of the sum. Task order == spec order, so results[i] is the outcome for specs[i]. PARTIAL
        // SUCCESS: per-variation Results go back as-is — the runner delivers the winners and refunds only the
        // losers; one failure no longer collapses the whole set fal already billed the successes of.
        var tasks = specs.Select(spec => RenderOneAsync(spec, editModel, imageRefs, step, cancellationToken)).ToArray();
        try
        {
            return await Task.WhenAll(tasks);
        }
        catch
        {
            // A task threw (cancellation, or an unexpected fault). WhenAll surfaces one, but sibling tasks may have
            // already produced a stream — dispose every successfully-produced one before propagating so none leak.
            foreach (var t in tasks.Where(t => t is { IsCompletedSuccessfully: true, Result.IsSuccess: true }))
                await t.Result.Value.DisposeAsync();
            throw;
        }
    }

    /// <summary>Renders a single variation: submit to the fal queue (one silent retry on a definitive rejection —
    /// see <see cref="SubmitAndAwaitAsync"/>), await completion, then download + re-encode the produced image to
    /// WebP (our storage format). Returns a failure Result (never throws) for any provider-side fault so the
    /// concurrent fan-out in <see cref="GenerateVariationsAsync"/> can collect per-variation outcomes; only
    /// cancellation propagates.</summary>
    private async Task<Result<Stream>> RenderOneAsync(
        RenderSpec spec,
        IFalEditModel editModel,
        List<string> imageRefs,
        string step,
        CancellationToken cancellationToken
    )
    {
        // The model-specific request body — shaped by the resolved profile (Nano Banana, MAI-Image, …) so each
        // model gets only the fields its schema accepts. The provider stays model-agnostic from here on.
        var payload = editModel.BuildRequestBody(spec, imageRefs);

        var result = await SubmitAndAwaitAsync(spec.ModelId, payload, step, cancellationToken);
        if (result.IsFailure)
            return Result.Failure<Stream>(result.Error);

        using var doc = result.Value;
        // Edit models return { images: [ { url } ], seed }.
        if (
            !doc.RootElement.TryGetProperty("images", out var images)
            || images.ValueKind != JsonValueKind.Array
            || images.GetArrayLength() == 0
            || !images[0].TryGetProperty("url", out var urlProp)
            || urlProp.GetString() is not { Length: > 0 } url
        )
            return Result.Failure<Stream>(AiStudioErrors.ProviderReturnedNoImage(step));

        // Variations are STORED, so they re-encode to our WebP storage format at the SourceQuality (Q90) baseline.
        return await DownloadAndReencodeAsync(
            url,
            spec.ModelId,
            step,
            (img, ct) => WebpEncoding.EncodeAsync(img, WebpEncoding.SourceQuality, ct),
            cancellationToken
        );
    }

    public async Task<Result<Stream>> UpscaleAsync(string imageUrl, CancellationToken cancellationToken)
    {
        const string step = "upscale";
        var opts = Opts;

        // Compute the model's upscale_factor from the ACTUAL source dimensions, so a 1080 social render and a
        // 2560 premium render both land near the configured print target instead of sharing a blind fixed
        // factor. Only the image HEADER travels through this server (a ranged GET, ~KBs) — fal downloads the
        // full multi-MB master itself from the same URL.
        double factor;
        try
        {
            var info = await IdentifyRemoteAsync(imageUrl, cancellationToken);
            // ×1–×4: below ×1 would ask the upscaler to downscale (only reachable with an oversized source —
            // the AlreadyUpscaled create guard blocks the normal path), and beyond ×4 the model invents more
            // detail than jewelry identity can afford.
            factor = Math.Clamp((double)opts.UpscaleTargetLongEdge / Math.Max(info.Width, info.Height), 1d, 4d);
        }
        catch (Exception ex) when (ResultBoundary.IsFault(ex, cancellationToken))
        {
            LogRequestError(ex, opts.UpscaleModelId, step);
            return Result.Failure<Stream>(AiStudioErrors.ProviderRequestFailed(step));
        }

        var payload = new
        {
            // The stored WebP variation goes up as-is, by URL — the same presigned pattern as BiRefNet; a
            // pixel upscaler needs no PNG normalisation pass.
            image_url = imageUrl,
            upscale_mode = "factor",
            upscale_factor = Math.Round(factor, 2),
            output_format = "png", // lossless transport; re-encoded to the print-grade WebP below
        };

        var result = await SubmitAndAwaitAsync(opts.UpscaleModelId, payload, step, cancellationToken);
        if (result.IsFailure)
            return Result.Failure<Stream>(result.Error);

        using var doc = result.Value;
        // SeedVR2 returns a single { image: { url } } — the same shape as BiRefNet, not the edit models' array.
        if (SingleImageUrl(doc) is not { } url)
            return Result.Failure<Stream>(AiStudioErrors.ProviderReturnedNoImage(step));

        // Stored like any variation, but at PrintQuality (Q95): the print master is the one variant whose
        // entire reason to exist is maximum fidelity — Q90's artifacts show on smooth metal at print sizes.
        return await DownloadAndReencodeAsync(
            url,
            opts.UpscaleModelId,
            step,
            (img, ct) => WebpEncoding.EncodeAsync(img, WebpEncoding.PrintQuality, ct),
            cancellationToken
        );
    }

    // ============================================================
    // fal queue transport
    // ============================================================

    /// <summary>
    /// Submits a request to the fal queue and polls until it completes, then fetches the result body.
    /// The caller owns the returned <see cref="JsonDocument"/> (dispose it).
    /// </summary>
    private async Task<Result<JsonDocument>> SubmitAndAwaitAsync(
        string modelId,
        object payload,
        string step,
        CancellationToken cancellationToken
    )
    {
        var opts = Opts;
        string statusUrl;
        string responseUrl;
        try
        {
            // Submit with ONE silent retry on a DEFINITIVE rejection: fal answered the POST with an error status,
            // so the request never entered the queue and nothing was billed — re-submitting cannot double-bill.
            // A POST that THREW instead is ambiguous (the request may have reached the queue with the response
            // lost) and is never retried, exactly like a poll timeout (§12 double-billing guard).
            var attempt = 1;
            while (true)
            {
                using var request = QueueRequest(
                    HttpMethod.Post,
                    $"{opts.BaseUrl}/{modelId}",
                    JsonContent.Create(payload, payload.GetType(), options: JsonOptions)
                );
                using var submit = await httpClient.SendAsync(request, cancellationToken);
                if (submit.IsSuccessStatusCode)
                {
                    await using var submitStream = await submit.Content.ReadAsStreamAsync(cancellationToken);
                    using var submitDoc = await JsonDocument.ParseAsync(
                        submitStream,
                        cancellationToken: cancellationToken
                    );
                    statusUrl = submitDoc.RootElement.GetProperty("status_url").GetString()!;
                    responseUrl = submitDoc.RootElement.GetProperty("response_url").GetString()!;
                    break;
                }

                LogRequestFailed(
                    modelId,
                    step,
                    (int)submit.StatusCode,
                    await ReadErrorBodyAsync(submit, cancellationToken)
                );
                if (attempt == MaxSubmitAttempts)
                    return Result.Failure<JsonDocument>(AiStudioErrors.ProviderRejected(step));
                LogSubmitRejectedRetrying(modelId, step, attempt);
                attempt++;
            }
        }
        catch (Exception ex) when (ResultBoundary.IsFault(ex, cancellationToken))
        {
            LogRequestError(ex, modelId, step);
            return Result.Failure<JsonDocument>(AiStudioErrors.ProviderRequestFailed(step));
        }

        var deadline = timeProvider.GetUtcNow().AddSeconds(opts.PollTimeoutSeconds);
        var interval = TimeSpan.FromSeconds(opts.PollIntervalSeconds);

        while (true)
        {
            if (timeProvider.GetUtcNow() >= deadline)
            {
                LogTimedOut(modelId, step);
                return Result.Failure<JsonDocument>(AiStudioErrors.ProviderTimedOut(step));
            }

            try
            {
                using var statusRequest = QueueRequest(HttpMethod.Get, statusUrl);
                using var status = await httpClient.SendAsync(statusRequest, cancellationToken);
                if (status.IsSuccessStatusCode)
                {
                    await using var statusStream = await status.Content.ReadAsStreamAsync(cancellationToken);
                    using var statusDoc = await JsonDocument.ParseAsync(
                        statusStream,
                        cancellationToken: cancellationToken
                    );
                    var state = statusDoc.RootElement.TryGetProperty("status", out var s) ? s.GetString() : null;
                    if (state == "COMPLETED")
                    {
                        using var responseRequest = QueueRequest(HttpMethod.Get, responseUrl);
                        using var resp = await httpClient.SendAsync(responseRequest, cancellationToken);
                        if (!resp.IsSuccessStatusCode)
                        {
                            LogRequestFailed(
                                modelId,
                                step,
                                (int)resp.StatusCode,
                                await ReadErrorBodyAsync(resp, cancellationToken)
                            );
                            return Result.Failure<JsonDocument>(AiStudioErrors.ProviderRequestFailed(step));
                        }
                        await using var respStream = await resp.Content.ReadAsStreamAsync(cancellationToken);
                        return Result.Success(
                            await JsonDocument.ParseAsync(respStream, cancellationToken: cancellationToken)
                        );
                    }
                }
            }
            catch (Exception ex) when (ResultBoundary.IsFault(ex, cancellationToken))
            {
                // Transient poll error (incl. a per-request HttpClient timeout) — log and keep polling until the
                // deadline. Genuine caller-cancellation is NOT caught here and propagates out of the loop.
                LogPollError(ex, modelId, step);
            }

            await Task.Delay(interval, timeProvider, cancellationToken);
        }
    }

    /// <summary>An HTTP request to the fal QUEUE API (submit/status/response), carrying the API key. Auth
    /// lives per-request — never as a client default header — so the key cannot leak onto non-fal hosts, and
    /// because presigned S3 URLs (the upscale header probe, the A/B direct-download path) REJECT any request
    /// carrying an extra <c>Authorization</c> header alongside their query-string signature.</summary>
    private HttpRequestMessage QueueRequest(HttpMethod method, string url, HttpContent? content = null) =>
        new(method, url)
        {
            Content = content,
            Headers = { Authorization = new AuthenticationHeaderValue("Key", Opts.ApiKey) },
        };

    // ============================================================
    // Image download & encoding
    // ============================================================

    /// <summary>
    /// Downloads a fal result image and re-encodes it via <paramref name="encode"/>. Download + decode are shared;
    /// only the target format differs by purpose — the cleaned product becomes a PNG fal-input
    /// (<see cref="EncodePngAsync"/>), a stored variation becomes WebP (<see cref="WebpEncoding"/>) — so the format
    /// is chosen by the caller rather than hard-coded here. Returns a failure Result (never throws) on any fault.
    /// </summary>
    private async Task<Result<Stream>> DownloadAndReencodeAsync(
        string url,
        string modelId,
        string step,
        Func<Image, CancellationToken, Task<MemoryStream>> encode,
        CancellationToken cancellationToken
    )
    {
        try
        {
            // ImageSharp handles non-seekable streams natively — no need to buffer the full download
            // into a MemoryStream first, which would allocate 2–5 MB per image for nothing.
            await using var network = await httpClient.GetStreamAsync(url, cancellationToken);
            using var image = await Image.LoadAsync(ImageDecoder.DecodeOptions, network, cancellationToken);
            var ms = await encode(image, cancellationToken);
            return Result.Success<Stream>(ms);
        }
        catch (Exception ex) when (ResultBoundary.IsFault(ex, cancellationToken))
        {
            LogRequestError(ex, modelId, step);
            return Result.Failure<Stream>(AiStudioErrors.ProviderRequestFailed(step));
        }
    }

    /// <summary>Lossless PNG encode for the cleaned product handed to fal as an <c>image_urls</c> input — preserves
    /// the background-removal alpha channel and is the one format every edit model accepts. Returns a seekable
    /// <see cref="MemoryStream"/> positioned at 0; the caller owns it.</summary>
    private static async Task<MemoryStream> EncodePngAsync(Image image, CancellationToken cancellationToken)
    {
        var ms = new MemoryStream();
        await image.SaveAsPngAsync(ms, cancellationToken);
        ms.Position = 0;
        return ms;
    }

    /// <summary>Reads a remote image's dimensions from its header alone: a ranged, unauthenticated GET for the
    /// first <see cref="HeaderProbeBytes"/> (presigned URLs reject an Authorization header), identified without
    /// a full decode. If the server ignored the Range header, <c>ResponseHeadersRead</c> + Identify's
    /// header-only read still stop after the first bytes — the full body is never buffered.</summary>
    private async Task<ImageInfo> IdentifyRemoteAsync(string imageUrl, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, imageUrl);
        request.Headers.Range = new RangeHeaderValue(0, HeaderProbeBytes - 1);
        using var response = await httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken
        );
        response.EnsureSuccessStatusCode();
        await using var probe = await response.Content.ReadAsStreamAsync(cancellationToken);
        return await Image.IdentifyAsync(ImageDecoder.DecodeOptions, probe, cancellationToken);
    }

    private static async Task<string> ToDataUriAsync(
        Stream source,
        string mimeType,
        CancellationToken cancellationToken
    )
    {
        source.Position = 0;

        // Short-circuit: in-memory sources (the cleaned PNG cutout) base64 straight from the buffer — no copy.
        // The fallback handles any non-MemoryStream the seam may pass.
        if (source is MemoryStream existing)
            return DataUri(mimeType, existing.GetBuffer(), (int)existing.Length);

        using var ms = new MemoryStream();
        await source.CopyToAsync(ms, cancellationToken);
        return DataUri(mimeType, ms.GetBuffer(), (int)ms.Length);
    }

    /// <summary>fal data-URI inputs: the declared mime must match the actual bytes — PNG for the cleaned
    /// cutout (alpha preserved, the one format every edit model accepts — see
    /// <see cref="RemoveBackgroundAsync"/>). Stored objects normally travel by URL; the one exception is a
    /// model that rejects WebP inputs, whose URL inputs arrive here PNG-normalised (see
    /// <see cref="IFalEditModel.AcceptsWebpInput"/>).</summary>
    private static string DataUri(string mimeType, byte[] buffer, int length) =>
        $"data:{mimeType};base64,{Convert.ToBase64String(buffer, 0, length)}";

    // ============================================================
    // Response parsing
    // ============================================================

    /// <summary>Parses the single-image response shape <c>{ image: { url } }</c> shared by BiRefNet
    /// (background removal) and SeedVR2 (upscale) — the edit models return an <c>images</c> ARRAY instead
    /// (see <see cref="RenderOneAsync"/>). Null when the shape (or a non-empty url) is missing.</summary>
    private static string? SingleImageUrl(JsonDocument doc) =>
        doc.RootElement.TryGetProperty("image", out var image)
        && image.TryGetProperty("url", out var urlProp)
        && urlProp.GetString() is { Length: > 0 } url
            ? url
            : null;

    /// <summary>
    /// Best-effort read of the provider's error body so a failed request logs WHY (e.g. fal's "Could not process
    /// the request..." model/moderation message), not just the status code. Truncated, and swallows its own faults
    /// so a body-read problem can never mask the original failure.
    /// </summary>
    private static async Task<string> ReadErrorBodyAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken
    )
    {
        try
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            return body.Length > 600 ? body[..600] : body;
        }
        catch (Exception)
        {
            return "<unavailable>";
        }
    }

    // ============================================================
    // Logging
    // ============================================================

    [LoggerMessage(
        LogLevel.Error,
        "fal.ai model id '{ModelId}' for {Step} has no request profile — unsupported or misconfigured AiStudio:FalAi model id."
    )]
    private partial void LogUnsupportedModel(string modelId, string step);

    [LoggerMessage(LogLevel.Error, "fal.ai request to {ModelId} for {Step} returned HTTP {StatusCode}: {Body}")]
    private partial void LogRequestFailed(string modelId, string step, int statusCode, string body);

    [LoggerMessage(LogLevel.Error, "fal.ai request to {ModelId} for {Step} threw.")]
    private partial void LogRequestError(Exception exception, string modelId, string step);

    [LoggerMessage(LogLevel.Warning, "fal.ai poll for {ModelId} ({Step}) threw; retrying until deadline.")]
    private partial void LogPollError(Exception exception, string modelId, string step);

    [LoggerMessage(LogLevel.Error, "fal.ai request to {ModelId} for {Step} timed out.")]
    private partial void LogTimedOut(string modelId, string step);

    [LoggerMessage(
        LogLevel.Warning,
        "fal.ai submit to {ModelId} for {Step} was rejected (attempt {Attempt}); retrying once — a rejected submit never entered the queue, so nothing was billed."
    )]
    private partial void LogSubmitRejectedRetrying(string modelId, string step, int attempt);
}
