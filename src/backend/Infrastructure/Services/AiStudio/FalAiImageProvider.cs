using System.Net.Http.Json;
using System.Text.Json;
using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Infrastructure.Services.Images;
using SixLabors.ImageSharp;

namespace KuyumSmart.Infrastructure.Services.AiStudio;

/// <summary>
/// Real fal.ai provider behind <see cref="IAiImageProvider"/>. The concrete background-removal and image-edit
/// models are NOT hard-coded here — they are resolved from <see cref="AiStudioOptions"/> (the edit model per
/// quality tier), keeping the pipeline model-agnostic. fal.ai is a queue-based, URL-in/URL-out API; this provider
/// bridges it to the stream-in/stream-out seam — it base64-encodes inputs as data URIs, submits to the queue,
/// polls until the request completes, downloads the produced image, and re-encodes it to WebP so the storage
/// contract (variations stored as <c>image/webp</c>) holds. Selected via <c>AiStudio:Provider=FalAi</c>;
/// otherwise <see cref="StubAiImageProvider"/> is used.
/// </summary>
public sealed partial class FalAiImageProvider(
    HttpClient httpClient,
    IOptionsMonitor<AiStudioOptions> options,
    FalEditModelResolver editModels,
    TimeProvider timeProvider,
    ILogger<FalAiImageProvider> logger
) : IAiImageProvider
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    // Read live, never cached in a field: IOptionsMonitor.CurrentValue reflects the latest appsettings.json after a
    // hot-reload, so model ids, poll timings and safety tolerance can be tuned without restarting the app. Each
    // operation captures a single snapshot at its start (var opts = Opts) for a consistent view across its lifetime
    // — a config change mid-render won't apply a half-old/half-new value to that in-flight request.
    private FalAiOptions Opts => options.CurrentValue.FalAi;

    public async Task<Result<Stream>> RemoveBackgroundAsync(string imageUrl, CancellationToken cancellationToken)
    {
        const string step = "background-removal";
        var opts = Opts;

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
        if (
            !doc.RootElement.TryGetProperty("image", out var image)
            || !image.TryGetProperty("url", out var urlProp)
            || urlProp.GetString() is not { Length: > 0 } url
        )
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

    public async Task<Result<IReadOnlyList<Stream>>> GenerateVariationsAsync(
        IReadOnlyList<Stream> imageInputs,
        IReadOnlyList<RenderSpec> specs,
        CancellationToken cancellationToken
    )
    {
        const string step = "render";

        if (specs.Count == 0)
            return Result.Success<IReadOnlyList<Stream>>([]);

        // The model id is resolved once by the runner and identical across specs, so pick the per-model request
        // profile up front: an unsupported / misconfigured model id fails fast here — before any base64 encode or
        // fal round-trip — with a clear log, instead of shaping a wrong body and getting a remote 422.
        var editModel = editModels.Resolve(specs[0].ModelId);
        if (editModel is null)
        {
            LogUnsupportedModel(specs[0].ModelId, step);
            return Result.Failure<IReadOnlyList<Stream>>(AiStudioErrors.ProviderRequestFailed(step));
        }

        // Encode every input once → one shared image_urls array reused across variations (each with its own prompt/seed).
        var dataUris = new List<string>(imageInputs.Count);
        foreach (var input in imageInputs)
            dataUris.Add(await ToDataUriAsync(input, cancellationToken));

        // Render every variation CONCURRENTLY: each is an independent fal queue round-trip (submit + poll, tens of
        // seconds) that shares only the read-only dataUris, so a 4-up finishes in roughly one render's wall-time
        // instead of the sum. Task order == spec order, so results[i] is the output for specs[i].
        var tasks = specs.Select(spec => RenderOneAsync(spec, editModel, dataUris, step, cancellationToken)).ToArray();
        Result<Stream>[] renders;
        try
        {
            renders = await Task.WhenAll(tasks);
        }
        catch
        {
            // A task threw (cancellation, or an unexpected fault). WhenAll surfaces one, but sibling tasks may have
            // already produced a stream — dispose every successfully-produced one before propagating so none leak.
            foreach (var t in tasks.Where(t => t is { IsCompletedSuccessfully: true, Result.IsSuccess: true }))
                await t.Result.Value.DisposeAsync();
            throw;
        }

        // All-or-nothing: if any variation failed, dispose the ones that succeeded and surface the first failure;
        // otherwise hand back the streams in spec order.
        if (renders.Any(r => r.IsFailure))
        {
            await DisposeAllAsync(renders.Where(r => r.IsSuccess).Select(r => r.Value).ToList());
            return Result.Failure<IReadOnlyList<Stream>>(renders.First(r => r.IsFailure).Error);
        }

        return Result.Success<IReadOnlyList<Stream>>(renders.Select(r => r.Value).ToList());
    }

    /// <summary>Renders a single variation: submit to the fal queue, await completion, then download + re-encode the
    /// produced image to WebP. Returns a failure Result (never throws) for any provider-side fault so the concurrent
    /// fan-out in <see cref="GenerateVariationsAsync"/> can collect per-variation outcomes; only cancellation propagates.</summary>
    private async Task<Result<Stream>> RenderOneAsync(
        RenderSpec spec,
        IFalEditModel editModel,
        List<string> dataUris,
        string step,
        CancellationToken cancellationToken
    )
    {
        // The model-specific request body — shaped by the resolved profile (Nano Banana, MAI-Image, …) so each
        // model gets only the fields its schema accepts. The provider stays model-agnostic from here on.
        var payload = editModel.BuildRequestBody(spec, dataUris);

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

        // Variations are STORED, so they re-encode to WebP (our storage format) at Q90.
        return await DownloadAndReencodeAsync(
            url,
            spec.ModelId,
            step,
            (img, ct) => WebpEncoding.EncodeAsync(img, 90, ct),
            cancellationToken
        );
    }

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
            using var body = JsonContent.Create(payload, payload.GetType(), options: JsonOptions);
            using var submit = await httpClient.PostAsync($"{opts.BaseUrl}/{modelId}", body, cancellationToken);
            if (!submit.IsSuccessStatusCode)
            {
                LogRequestFailed(
                    modelId,
                    step,
                    (int)submit.StatusCode,
                    await ReadErrorBodyAsync(submit, cancellationToken)
                );
                return Result.Failure<JsonDocument>(AiStudioErrors.ProviderRequestFailed(step));
            }

            await using var submitStream = await submit.Content.ReadAsStreamAsync(cancellationToken);
            using var submitDoc = await JsonDocument.ParseAsync(submitStream, cancellationToken: cancellationToken);
            statusUrl = submitDoc.RootElement.GetProperty("status_url").GetString()!;
            responseUrl = submitDoc.RootElement.GetProperty("response_url").GetString()!;
        }
        catch (Exception ex) when (IsProviderFault(ex, cancellationToken))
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
                using var status = await httpClient.GetAsync(statusUrl, cancellationToken);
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
                        using var resp = await httpClient.GetAsync(responseUrl, cancellationToken);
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
            catch (Exception ex) when (IsProviderFault(ex, cancellationToken))
            {
                // Transient poll error (incl. a per-request HttpClient timeout) — log and keep polling until the
                // deadline. Genuine caller-cancellation is NOT caught here and propagates out of the loop.
                LogPollError(ex, modelId, step);
            }

            await Task.Delay(interval, timeProvider, cancellationToken);
        }
    }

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
        catch (Exception ex) when (IsProviderFault(ex, cancellationToken))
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

    /// <summary>
    /// True for any fault that should be converted to a failure <see cref="Result"/> rather than allowed to
    /// propagate — i.e. everything EXCEPT a cancellation actually requested by the caller's token. This is the
    /// guard the provider's catch filters use: an <see cref="HttpClient.Timeout"/> surfaces as a
    /// <see cref="TaskCanceledException"/> (which derives from <see cref="OperationCanceledException"/>) whose
    /// token is NOT the caller's, so a bare <c>when (ex is not OperationCanceledException)</c> would wrongly let a
    /// provider-side timeout escape as if the caller had cancelled — faulting the whole all-or-nothing render
    /// instead of returning ProviderRequestFailed. Checking <see cref="CancellationToken.IsCancellationRequested"/>
    /// keeps only genuine caller-cancellation propagating.
    /// </summary>
    private static bool IsProviderFault(Exception ex, CancellationToken cancellationToken) =>
        ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested;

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

    private static async Task DisposeAllAsync(List<Stream> streams)
    {
        foreach (var s in streams)
            await s.DisposeAsync();
    }

    private static async Task<string> ToDataUriAsync(Stream source, CancellationToken cancellationToken)
    {
        source.Position = 0;

        // Short-circuit: the cleaned input arrives as a PNG MemoryStream (RemoveBackgroundAsync → EncodePngAsync),
        // so base64 straight from its buffer — no copy. The fallback handles any non-MemoryStream the seam may pass.
        if (source is MemoryStream existing)
            return PngDataUri(existing.GetBuffer(), (int)existing.Length);

        using var ms = new MemoryStream();
        await source.CopyToAsync(ms, cancellationToken);
        return PngDataUri(ms.GetBuffer(), (int)ms.Length);
    }

    /// <summary>fal <c>image_urls</c> entries are PNG data URIs (see <see cref="RemoveBackgroundAsync"/>): PNG is the
    /// universally-accepted edit-model input format and preserves the background-removal alpha channel.</summary>
    private static string PngDataUri(byte[] buffer, int length) =>
        $"data:image/png;base64,{Convert.ToBase64String(buffer, 0, length)}";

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
}
