using System.Net.Http.Json;
using System.Text.Json;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Infrastructure.Services.Images;
using SixLabors.ImageSharp;

namespace KuyumSmart.Infrastructure.Services.AiStudio;

/// <summary>
/// Real fal.ai provider behind <see cref="IAiImageProvider"/>: BiRefNet v2 for background removal and
/// FLUX.2 Pro edit for variations. fal.ai is a queue-based, URL-in/URL-out API; this provider bridges it
/// to the stream-in/stream-out seam — it base64-encodes inputs as data URIs, submits to the queue, polls
/// until the request completes, downloads the produced image, and re-encodes it to WebP so the storage
/// contract (variations stored as <c>image/webp</c>) holds. Selected via <c>AiStudio:Provider=FalAi</c>;
/// otherwise <see cref="StubAiImageProvider"/> is used.
/// </summary>
public sealed partial class FalAiImageProvider(
    HttpClient httpClient,
    IOptions<AiStudioOptions> options,
    TimeProvider timeProvider,
    ILogger<FalAiImageProvider> logger
) : IAiImageProvider
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly FalAiOptions opts = options.Value.FalAi;

    public async Task<Result<Stream>> RemoveBackgroundAsync(string imageUrl, CancellationToken cancellationToken)
    {
        const string step = "background-removal";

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

        // Q95: high fidelity; lossy WebP preserves the alpha channel produced by background removal.
        return await DownloadAndReencodeAsync(url, opts.BackgroundRemovalModelId, quality: 95, step, cancellationToken);
    }

    public async Task<Result<IReadOnlyList<Stream>>> GenerateVariationsAsync(
        Stream cleanedSource,
        int count,
        RenderSpec spec,
        CancellationToken cancellationToken
    )
    {
        const string step = "render";
        // Encode the reference image once; every variation reuses the same data URI with a distinct seed.
        var dataUri = await ToDataUriAsync(cleanedSource, cancellationToken);

        var outputs = new List<Stream>(count);
        try
        {
            for (var i = 0; i < count; i++)
            {
                var payload = new
                {
                    prompt = spec.Prompt,
                    image_urls = new[] { dataUri },
                    seed = spec.Seed + i, // preset-distinct, per-variation reproducible
                    output_format = "png", // lossless transport; we re-encode to WebP below
                    safety_tolerance = opts.SafetyTolerance,
                };

                var result = await SubmitAndAwaitAsync(opts.EditModelId, payload, step, cancellationToken);
                if (result.IsFailure)
                    return await FailAndDisposeAsync(outputs, result.Error);

                using var doc = result.Value;
                // FLUX returns { images: [ { url } ], seed }.
                if (
                    !doc.RootElement.TryGetProperty("images", out var images)
                    || images.ValueKind != JsonValueKind.Array
                    || images.GetArrayLength() == 0
                    || !images[0].TryGetProperty("url", out var urlProp)
                    || urlProp.GetString() is not { Length: > 0 } url
                )
                    return await FailAndDisposeAsync(outputs, AiStudioErrors.ProviderReturnedNoImage(step));

                var webp = await DownloadAndReencodeAsync(url, opts.EditModelId, quality: 90, step, cancellationToken);
                if (webp.IsFailure)
                    return await FailAndDisposeAsync(outputs, webp.Error);

                outputs.Add(webp.Value);
            }
        }
        catch
        {
            await DisposeAllAsync(outputs);
            throw;
        }

        return Result.Success<IReadOnlyList<Stream>>(outputs);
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
        string statusUrl;
        string responseUrl;
        try
        {
            using var body = JsonContent.Create(payload, payload.GetType(), options: JsonOptions);
            using var submit = await httpClient.PostAsync($"{opts.BaseUrl}/{modelId}", body, cancellationToken);
            if (!submit.IsSuccessStatusCode)
            {
                LogRequestFailed(modelId, step, (int)submit.StatusCode);
                return Result.Failure<JsonDocument>(AiStudioErrors.ProviderRequestFailed(step));
            }

            await using var submitStream = await submit.Content.ReadAsStreamAsync(cancellationToken);
            using var submitDoc = await JsonDocument.ParseAsync(submitStream, cancellationToken: cancellationToken);
            statusUrl = submitDoc.RootElement.GetProperty("status_url").GetString()!;
            responseUrl = submitDoc.RootElement.GetProperty("response_url").GetString()!;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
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
                            LogRequestFailed(modelId, step, (int)resp.StatusCode);
                            return Result.Failure<JsonDocument>(AiStudioErrors.ProviderRequestFailed(step));
                        }
                        await using var respStream = await resp.Content.ReadAsStreamAsync(cancellationToken);
                        return Result.Success(
                            await JsonDocument.ParseAsync(respStream, cancellationToken: cancellationToken)
                        );
                    }
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Transient poll error — log and keep polling until the deadline.
                LogPollError(ex, modelId, step);
            }

            await Task.Delay(interval, timeProvider, cancellationToken);
        }
    }

    private async Task<Result<Stream>> DownloadAndReencodeAsync(
        string url,
        string modelId,
        int quality,
        string step,
        CancellationToken cancellationToken
    )
    {
        try
        {
            // ImageSharp handles non-seekable streams natively — no need to buffer the full download
            // into a MemoryStream first, which would allocate 2–5 MB per image for nothing.
            await using var network = await httpClient.GetStreamAsync(url, cancellationToken);
            using var image = await Image.LoadAsync(ImageDecoder.DecodeOptions, network, cancellationToken);
            var ms = await WebpEncoding.EncodeAsync(image, quality, cancellationToken);
            return Result.Success<Stream>(ms);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogRequestError(ex, modelId, step);
            return Result.Failure<Stream>(AiStudioErrors.ProviderRequestFailed(step));
        }
    }

    private static async Task<Result<IReadOnlyList<Stream>>> FailAndDisposeAsync(List<Stream> produced, Error error)
    {
        await DisposeAllAsync(produced);
        return Result.Failure<IReadOnlyList<Stream>>(error);
    }

    private static async Task DisposeAllAsync(List<Stream> streams)
    {
        foreach (var s in streams)
            await s.DisposeAsync();
    }

    private static async Task<string> ToDataUriAsync(Stream source, CancellationToken cancellationToken)
    {
        source.Position = 0;

        // Short-circuit: if the caller already has a MemoryStream (the common case — the WebP output
        // from DownloadAndReencodeAsync is a MemoryStream) encode directly from its buffer, no copy.
        if (source is MemoryStream existing)
            return $"data:image/webp;base64,{Convert.ToBase64String(existing.GetBuffer(), 0, (int)existing.Length)}";

        using var ms = new MemoryStream();
        await source.CopyToAsync(ms, cancellationToken);
        return $"data:image/webp;base64,{Convert.ToBase64String(ms.GetBuffer(), 0, (int)ms.Length)}";
    }

    [LoggerMessage(LogLevel.Error, "fal.ai request to {ModelId} for {Step} returned HTTP {StatusCode}.")]
    private partial void LogRequestFailed(string modelId, string step, int statusCode);

    [LoggerMessage(LogLevel.Error, "fal.ai request to {ModelId} for {Step} threw.")]
    private partial void LogRequestError(Exception exception, string modelId, string step);

    [LoggerMessage(LogLevel.Warning, "fal.ai poll for {ModelId} ({Step}) threw; retrying until deadline.")]
    private partial void LogPollError(Exception exception, string modelId, string step);

    [LoggerMessage(LogLevel.Error, "fal.ai request to {ModelId} for {Step} timed out.")]
    private partial void LogTimedOut(string modelId, string step);
}
