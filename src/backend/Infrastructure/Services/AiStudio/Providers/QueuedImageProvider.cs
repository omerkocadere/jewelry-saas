using System.Net.Http.Headers;
using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Infrastructure.Services.Common;
using KuyumSmart.Infrastructure.Services.Images;
using SixLabors.ImageSharp;

namespace KuyumSmart.Infrastructure.Services.AiStudio.Providers;

/// <summary>
/// The whole render pipeline for any submit → poll → fetch image API, with the vendor's wire dialect behind
/// <see cref="IAiImageDialect"/>. fal.ai and kie.ai differ only in how a request is addressed, submitted and
/// read back; everything that is actually delicate — the concurrent fan-out and its dispose-on-throw, the
/// single-resubmit double-billing guard, the <see cref="TimeProvider"/> deadline, the
/// <see cref="ResultBoundary"/> catch discipline, stream ownership, download and re-encoding — is identical, so
/// it lives here exactly once. A second vendor is a dialect, never a second copy of this file.
/// <para>
/// Named for its assumption: a future provider that is NOT submit-and-poll (webhooks, synchronous, streaming)
/// should implement <see cref="IAiImageProvider"/> directly rather than bend this class.
/// </para>
/// The API key never touches this class: it holds the PLAIN, unauthenticated HTTP client used for presigned-S3
/// sources and vendor result CDNs, while each dialect holds its own authenticated one. Presigned URLs reject a
/// stray <c>Authorization</c> header, and separating the clients makes that a structural guarantee instead of a
/// rule someone has to remember.
/// </summary>
public sealed partial class QueuedImageProvider(
    IAiImageDialect dialect,
    HttpClient io,
    ImageModelCatalog catalog,
    IOptionsMonitor<AiStudioOptions> options,
    TimeProvider timeProvider,
    ILogger<QueuedImageProvider> logger
) : IAiImageProvider
{
    // ============================================================
    // Fields & constants
    // ============================================================

    /// <summary>Submit attempts per call: the initial POST plus ONE silent retry, taken only when the vendor
    /// answered with a definitive, retryable rejection — never queued, nothing billed, so re-submitting is
    /// double-billing-safe. A thrown POST is ambiguous and gets no retry (§12 guard).</summary>
    private const int MaxSubmitAttempts = 2;

    /// <summary>First bytes fetched to identify a remote image's dimensions. Every format we store (our own
    /// WebP encodes) carries its size in the first chunk headers, so 64 KB is generous headroom.</summary>
    private const int HeaderProbeBytes = 64 * 1024;

    // Read live, never cached in a field: IOptionsMonitor.CurrentValue reflects the latest appsettings after a
    // hot reload, so poll timings and pipeline switches can be tuned without restarting.
    private ImageQueueOptions Queue => options.CurrentValue.Queue;

    /// <summary>
    /// 0 until this instance has reported a <see cref="RejectionKind.Account"/> fault, 1 after. This provider is
    /// registered SCOPED and Hangfire opens one scope per render job, so the field's lifetime is exactly one job —
    /// which makes it the natural place to collapse "the vendor account is empty" from once per VARIATION down to
    /// once per JOB. Without it a 4-variation job wrote four byte-identical Critical lines, and an 8-variation one
    /// wrote eight: a count that tracked the fan-out width rather than the incident.
    /// <para><see cref="Interlocked"/>, not a plain bool: variations are submitted concurrently, so several
    /// threads can reach the check in the same instant.</para>
    /// </summary>
    private int accountFaultReported;

    /// <summary>
    /// Running total of what the vendor billed across every request this instance made. Same lifetime argument as
    /// <see cref="accountFaultReported"/>: scoped registration plus one Hangfire scope per job means this instance
    /// spans one job, so the sum is per-job without anyone resetting it.
    /// <para>Null until a vendor actually reports a cost — not 0, which would read as "this job was free" for a
    /// vendor that simply never says (fal today).</para>
    /// </summary>
    private decimal? vendorCreditsUsed;

    /// <summary>Guards <see cref="vendorCreditsUsed"/>: variations poll concurrently, and decimal is too wide for
    /// an <see cref="Interlocked"/> add.</summary>
    private readonly Lock vendorCreditsGate = new();

    // ============================================================
    // Public API
    // ============================================================

    public decimal? VendorCreditsUsed
    {
        get
        {
            lock (vendorCreditsGate)
                return vendorCreditsUsed;
        }
    }

    /// <summary>
    /// Books what the vendor billed for ONE finished request: into the per-job total, and into the log beside the
    /// model and step so a single query answers what an operation costs us without a DB read. No-ops when the
    /// vendor reports nothing, so a silent vendor never fills the log with empty cost lines.
    /// </summary>
    private void RecordVendorCost(PollOutcome.Completed done, string vendor, string modelId, string step, string taskId)
    {
        if (done.VendorCredits is not decimal credits)
            return;

        lock (vendorCreditsGate)
            vendorCreditsUsed = (vendorCreditsUsed ?? 0m) + credits;

        LogVendorCost(vendor, modelId, step, taskId, credits);
    }

    public string EditModelFor(AiImageTier tier) => dialect.EditModelFor(tier);

    public string UpscaleModelId => dialect.UpscaleModelId;

    public async Task<Result<ProviderImageInput>> PrepareSourceAsync(
        string imageUrl,
        CancellationToken cancellationToken
    )
    {
        const string step = "background-removal";

        // A/B-1 (direct-edit vs cutout, playbook §2): with SkipBackgroundRemoval the cutout model is skipped and
        // the source is handed to the edit model BY URL — the vendor fetches it itself, so not a single byte
        // crosses this server and nothing is base64-inflated. (This used to download and PNG-re-encode the
        // source on every render just to hand back a stream the caller immediately inlined; that work bought
        // nothing, and kie rejects inline data outright.)
        if (Queue.SkipBackgroundRemoval)
            return Result.Success<ProviderImageInput>(new ProviderImageInput.Url(imageUrl));

        var modelId = dialect.BackgroundRemovalModelId;
        if (string.IsNullOrWhiteSpace(modelId))
        {
            LogNoBackgroundRemovalModel(dialect.Vendor.ToString());
            return Result.Failure<ProviderImageInput>(AiStudioErrors.ProviderRequestFailed(step));
        }

        var result = await SubmitAndAwaitAsync(
            modelId,
            dialect.BuildBackgroundRemovalInput(imageUrl),
            step,
            cancellationToken
        );
        if (result.IsFailure)
            return Result.Failure<ProviderImageInput>(result.Error);

        // PNG, not WebP: this cleaned cutout's only consumer is the edit model (as an image input), and PNG is
        // the one input format every edit model accepts while preserving the alpha channel from background
        // removal. MAI-Image-2.5 rejects a WebP input with a misleading 422 "could not process… prompt" (the
        // failure is the image, mis-reported on the prompt field); Nano Banana tolerates WebP, so the shared
        // input format must be the strict superset — PNG. Lossless also avoids a needless lossy hop.
        var cutout = await DownloadAndReencodeAsync(result.Value[0], modelId, step, EncodePngAsync, cancellationToken);
        return cutout.IsFailure
            ? Result.Failure<ProviderImageInput>(cutout.Error)
            : Result.Success<ProviderImageInput>(new ProviderImageInput.InMemory(cutout.Value, "image/png"));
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
        // profile up front: an unsupported / misconfigured model id fails fast here — before any encode or
        // round-trip — with a clear log, instead of shaping a wrong body and getting a remote validation error.
        var profile = catalog.Resolve(dialect.Vendor, specs[0].ModelId);
        if (profile is null)
        {
            LogUnsupportedModel(dialect.Vendor.ToString(), specs[0].ModelId, step);
            return Fail(specs, AiStudioErrors.ProviderRequestFailed(step));
        }

        // Resolve every input once → one shared image array reused across variations (each with its own
        // prompt/seed). URL inputs pass through untouched: the vendor downloads them itself, so the bytes never
        // travel through this server. In-memory inputs are inlined as base64 data URIs — which only some
        // vendors accept.
        var imageRefs = new List<string>(imageInputs.Count);
        foreach (var input in imageInputs)
        {
            switch (input)
            {
                case ProviderImageInput.Url(var url) when profile.AcceptsWebpInput:
                    imageRefs.Add(url);
                    break;

                case ProviderImageInput.Url(var url) when profile.AcceptsInlineImageData:
                    // Stored objects are always WebP (storage contract), and this model rejects WebP inputs —
                    // so the URL fast path would fail validation. Pay the one-time download here and hand the
                    // model a lossless PNG data URI instead.
                    var normalized = await DownloadAndReencodeAsync(
                        url,
                        specs[0].ModelId,
                        step,
                        EncodePngAsync,
                        cancellationToken
                    );
                    if (normalized.IsFailure)
                        return Fail(specs, normalized.Error);
                    await using (var png = normalized.Value)
                        imageRefs.Add(await ToDataUriAsync(png, "image/png", cancellationToken));
                    break;

                case ProviderImageInput.Url:
                    // The model takes neither WebP by URL nor inline bytes, so there is no way to hand it this
                    // input at all. A configuration problem, not a runtime one — say so plainly.
                    LogInputShapeUnsupported(dialect.Vendor.ToString(), specs[0].ModelId, "webp-url");
                    return Fail(specs, AiStudioErrors.ProviderRequestFailed(step));

                case ProviderImageInput.InMemory(var stream, var mimeType) when profile.AcceptsInlineImageData:
                    imageRefs.Add(await ToDataUriAsync(stream, mimeType, cancellationToken));
                    break;

                case ProviderImageInput.InMemory:
                    // The cutout exists only in memory and this vendor refuses inline data (kie answers
                    // "image_urls file type not supported"), so it would have to be uploaded to storage first —
                    // which this seam deliberately does not do. Fail fast with the real reason instead of
                    // letting the vendor reject a multi-MB body.
                    LogInputShapeUnsupported(dialect.Vendor.ToString(), specs[0].ModelId, "inline-bytes");
                    return Fail(specs, AiStudioErrors.ProviderRequestFailed(step));
            }
        }

        // Render every variation CONCURRENTLY: each is an independent queue round-trip (submit + poll, tens of
        // seconds) that shares only the read-only imageRefs, so a 4-up finishes in roughly one render's
        // wall-time instead of the sum. Task order == spec order, so results[i] is the outcome for specs[i].
        // PARTIAL SUCCESS: per-variation Results go back as-is — the runner delivers the winners and refunds
        // only the losers; one failure no longer collapses a whole set the vendor already billed us for.
        var tasks = specs.Select(spec => RenderOneAsync(spec, profile, imageRefs, step, cancellationToken)).ToArray();
        try
        {
            return await Task.WhenAll(tasks);
        }
        catch
        {
            // A task threw (cancellation, or an unexpected fault). WhenAll surfaces one, but sibling tasks may
            // have already produced a stream — dispose every successfully-produced one before propagating.
            foreach (var t in tasks.Where(t => t is { IsCompletedSuccessfully: true, Result.IsSuccess: true }))
                await t.Result.Value.DisposeAsync();
            throw;
        }
    }

    public async Task<Result<Stream>> UpscaleAsync(string imageUrl, CancellationToken cancellationToken)
    {
        const string step = "upscale";
        var modelId = dialect.UpscaleModelId;

        object input;
        try
        {
            // The dialect decides whether to invoke the probe: fal's SeedVR2 needs a factor derived from the
            // ACTUAL source size (so a 1080 social render and a 2560 premium render both land near the print
            // target instead of sharing a blind fixed factor), while a vendor whose upscaler takes no factor
            // never issues the ranged GET at all. A probe failure throws from inside and lands in this catch.
            input = await dialect.BuildUpscaleInputAsync(
                imageUrl,
                ct => IdentifyRemoteAsync(imageUrl, ct),
                cancellationToken
            );
        }
        catch (Exception ex) when (ResultBoundary.IsFault(ex, cancellationToken))
        {
            LogRequestError(ex, dialect.Vendor.ToString(), modelId, step);
            return Result.Failure<Stream>(AiStudioErrors.ProviderRequestFailed(step));
        }

        var result = await SubmitAndAwaitAsync(modelId, input, step, cancellationToken);
        if (result.IsFailure)
            return Result.Failure<Stream>(result.Error);

        // Stored like any variation, but at PrintQuality (Q95): the print master is the one variant whose
        // entire reason to exist is maximum fidelity — Q90's artifacts show on smooth metal at print sizes.
        return await DownloadAndReencodeAsync(
            result.Value[0],
            modelId,
            step,
            (img, ct) => WebpEncoding.EncodeAsync(img, WebpEncoding.PrintQuality, ct),
            cancellationToken
        );
    }

    /// <summary>Renders a single variation: submit, await completion, then download + re-encode the produced
    /// image to WebP (our storage format). Returns a failed outcome (never throws) for any provider-side fault
    /// so the concurrent fan-out can collect per-variation outcomes; only cancellation propagates.</summary>
    private async Task<Result<Stream>> RenderOneAsync(
        RenderSpec spec,
        IImageModelProfile profile,
        List<string> imageRefs,
        string step,
        CancellationToken cancellationToken
    )
    {
        var result = await SubmitAndAwaitAsync(
            spec.ModelId,
            profile.BuildInput(spec, imageRefs),
            step,
            cancellationToken
        );
        if (result.IsFailure)
            return Result.Failure<Stream>(result.Error);

        // Variations are STORED, so they re-encode to our WebP storage format at the SourceQuality (Q90) baseline.
        return await DownloadAndReencodeAsync(
            result.Value[0],
            spec.ModelId,
            step,
            (img, ct) => WebpEncoding.EncodeAsync(img, WebpEncoding.SourceQuality, ct),
            cancellationToken
        );
    }

    private static IReadOnlyList<Result<Stream>> Fail(IReadOnlyList<RenderSpec> specs, Error error) =>
        [.. specs.Select(_ => Result.Failure<Stream>(error))];

    // ============================================================
    // Queue transport — the one loop both vendors share
    // ============================================================

    /// <summary>
    /// Submits a request and polls until the dialect reports a terminal outcome, then returns the produced image
    /// URLs together with what the vendor billed. Vendor JSON never escapes the dialect, which is what lets the
    /// three call sites above stay identical across vendors instead of each re-parsing a vendor-shaped response.
    /// </summary>
    private async Task<Result<IReadOnlyList<string>>> SubmitAndAwaitAsync(
        string modelId,
        object input,
        string step,
        CancellationToken cancellationToken
    )
    {
        // ONE snapshot for this call's whole lifetime, so a hot reload mid-render can't apply a half-old,
        // half-new deadline to a request already in flight.
        var queue = Queue;
        var vendor = dialect.Vendor.ToString();
        QueueTicket ticket;

        try
        {
            // Submit with ONE silent retry on a DEFINITIVE, retryable rejection: the vendor answered the POST
            // with an error, so the request never entered the queue and nothing was billed — re-submitting
            // cannot double-bill. A POST that THREW instead is ambiguous (it may have reached the queue with
            // the response lost) and is never retried; that is why the throw path is the catch below, which has
            // no retry in it at all, rather than a flag on this loop.
            var attempt = 1;
            while (true)
            {
                var outcome = await dialect.SubmitAsync(modelId, input, cancellationToken);
                if (outcome is SubmitOutcome.Queued queued)
                {
                    ticket = queued.Ticket;
                    break;
                }

                var rejected = (SubmitOutcome.Rejected)outcome;

                // An ACCOUNT fault is not this request's problem and not this tenant's: one vendor account serves
                // every tenant, so the balance or the key has failed for all of them at once and no prompt change
                // fixes it. Report it ONCE per job, at Critical, and say what to do — then fail with the distinct
                // error so the runner can tell an operator problem from a rejected scene.
                if (rejected.Kind is RejectionKind.Account)
                {
                    if (Interlocked.Exchange(ref accountFaultReported, 1) == 0)
                        LogVendorAccountUnusable(vendor, rejected.Code, rejected.Body);

                    return Result.Failure<IReadOnlyList<string>>(AiStudioErrors.ProviderAccountUnusable(step));
                }

                LogRequestFailed(vendor, modelId, step, rejected.Code, rejected.Body);
                if (!rejected.Retryable || attempt == MaxSubmitAttempts)
                    return Result.Failure<IReadOnlyList<string>>(AiStudioErrors.ProviderRejected(step));

                LogSubmitRejectedRetrying(vendor, modelId, step, attempt);
                attempt++;
            }
        }
        catch (Exception ex) when (ResultBoundary.IsFault(ex, cancellationToken))
        {
            LogRequestError(ex, vendor, modelId, step);
            return Result.Failure<IReadOnlyList<string>>(AiStudioErrors.ProviderRequestFailed(step));
        }

        var deadline = timeProvider.GetUtcNow().AddSeconds(queue.PollTimeoutSeconds);
        var interval = TimeSpan.FromSeconds(queue.PollIntervalSeconds);

        while (true)
        {
            if (timeProvider.GetUtcNow() >= deadline)
            {
                LogTimedOut(vendor, modelId, step, ticket.Id);
                return Result.Failure<IReadOnlyList<string>>(AiStudioErrors.ProviderTimedOut(step));
            }

            try
            {
                switch (await dialect.PollAsync(ticket, cancellationToken))
                {
                    case PollOutcome.Completed { ImageUrls.Count: > 0 } done:
                        RecordVendorCost(done, vendor, modelId, step, ticket.Id);
                        return Result.Success(done.ImageUrls);

                    case PollOutcome.Completed empty:
                        // Still billed: the vendor ran the request and only the result is missing, so the cost is
                        // recorded before the failure return. Dropping it here would understate what a job spent,
                        // and the no-image case is exactly when we most want the number.
                        RecordVendorCost(empty, vendor, modelId, step, ticket.Id);
                        LogCompletedWithoutImage(vendor, modelId, step, ticket.Id);
                        return Result.Failure<IReadOnlyList<string>>(AiStudioErrors.ProviderReturnedNoImage(step));

                    // A terminal vendor-side failure. Fail NOW instead of burning the remaining poll window and
                    // then mis-reporting a moderation or validation rejection as a timeout.
                    //
                    // An ACCOUNT fault can first appear HERE rather than on submit — a key revoked or a balance
                    // drained after this batch was already accepted into the queue. It gets the same treatment as
                    // on the submit path (one Critical per job, distinct error), because the consequence is
                    // identical: no prompt change helps, and every tenant's next render fails the same way.
                    case PollOutcome.Failed(var code, var message, var kind):
                        if (kind is RejectionKind.Account)
                        {
                            if (Interlocked.Exchange(ref accountFaultReported, 1) == 0)
                                LogVendorAccountUnusable(vendor, 0, $"{code}: {message}");

                            return Result.Failure<IReadOnlyList<string>>(AiStudioErrors.ProviderAccountUnusable(step));
                        }

                        LogProviderFailed(vendor, modelId, step, ticket.Id, code, message);
                        return Result.Failure<IReadOnlyList<string>>(AiStudioErrors.ProviderRejected(step));

                    case PollOutcome.Pending:
                        break;
                }
            }
            catch (Exception ex) when (ResultBoundary.IsFault(ex, cancellationToken))
            {
                // Transient poll error (incl. a per-request HttpClient timeout) — log and keep polling until the
                // deadline. Genuine caller-cancellation is NOT caught here and propagates out of the loop.
                LogPollError(ex, vendor, modelId, step, ticket.Id);
            }

            await Task.Delay(interval, timeProvider, cancellationToken);
        }
    }

    // ============================================================
    // Image download & encoding
    // ============================================================

    /// <summary>
    /// Downloads a result image and re-encodes it via <paramref name="encode"/>. Download + decode are shared;
    /// only the target format differs by purpose — a cutout becomes PNG, a stored variation WebP — so the format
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
            await using var network = await io.GetStreamAsync(url, cancellationToken);
            using var image = await Image.LoadAsync(ImageDecoder.DecodeOptions, network, cancellationToken);
            var ms = await encode(image, cancellationToken);
            return Result.Success<Stream>(ms);
        }
        catch (Exception ex) when (ResultBoundary.IsFault(ex, cancellationToken))
        {
            LogRequestError(ex, dialect.Vendor.ToString(), modelId, step);
            return Result.Failure<Stream>(AiStudioErrors.ProviderRequestFailed(step));
        }
    }

    /// <summary>Lossless PNG encode for a cleaned product handed to a model as an image input — preserves the
    /// background-removal alpha channel and is the one format every edit model accepts. Returns a seekable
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
    private async Task<PixelSize> IdentifyRemoteAsync(string imageUrl, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, imageUrl);
        request.Headers.Range = new RangeHeaderValue(0, HeaderProbeBytes - 1);
        using var response = await io.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        await using var probe = await response.Content.ReadAsStreamAsync(cancellationToken);
        var info = await Image.IdentifyAsync(ImageDecoder.DecodeOptions, probe, cancellationToken);
        return new PixelSize(info.Width, info.Height);
    }

    private static async Task<string> ToDataUriAsync(
        Stream source,
        string mimeType,
        CancellationToken cancellationToken
    )
    {
        source.Position = 0;

        // Short-circuit: in-memory sources (a cleaned PNG cutout) base64 straight from the buffer — no copy.
        // The fallback handles any non-MemoryStream the seam may pass.
        if (source is MemoryStream existing)
            return DataUri(mimeType, existing.GetBuffer(), (int)existing.Length);

        using var ms = new MemoryStream();
        await source.CopyToAsync(ms, cancellationToken);
        return DataUri(mimeType, ms.GetBuffer(), (int)ms.Length);
    }

    /// <summary>Data-URI inputs: the declared mime must match the actual bytes — PNG for a cleaned cutout
    /// (alpha preserved, the one format every edit model accepts).</summary>
    private static string DataUri(string mimeType, byte[] buffer, int length) =>
        $"data:{mimeType};base64,{Convert.ToBase64String(buffer, 0, length)}";

    // ============================================================
    // Logging — {Vendor} rides on every message so one query can separate fal from kie
    // ============================================================

    [LoggerMessage(
        LogLevel.Error,
        "{Vendor}: model id '{ModelId}' for {Step} has no request profile — unsupported or misconfigured model id."
    )]
    private partial void LogUnsupportedModel(string vendor, string modelId, string step);

    [LoggerMessage(
        LogLevel.Error,
        "{Vendor}: model '{ModelId}' accepts neither the stored input's format nor {Shape}; the pipeline has no way to hand it this source."
    )]
    private partial void LogInputShapeUnsupported(string vendor, string modelId, string shape);

    [LoggerMessage(
        LogLevel.Error,
        "{Vendor}: background removal is enabled but no cutout model is configured for this provider."
    )]
    private partial void LogNoBackgroundRemovalModel(string vendor);

    [LoggerMessage(LogLevel.Error, "{Vendor}: request to {ModelId} for {Step} was rejected with {Code}: {Body}")]
    private partial void LogRequestFailed(string vendor, string modelId, string step, int code, string body);

    [LoggerMessage(
        LogLevel.Information,
        "{Vendor}: {ModelId} for {Step} (task {TaskId}) billed {Credits} vendor credits."
    )]
    private partial void LogVendorCost(string vendor, string modelId, string step, string taskId, decimal credits);

    /// <summary>Critical, not Error: every other entry here describes one failed request, while this one means the
    /// platform has stopped rendering for EVERY tenant until a human tops up the balance or replaces the key.
    /// Deliberately carries no model or step — neither is the cause, and naming them invites the reader to look
    /// for a payload bug that is not there.</summary>
    [LoggerMessage(
        LogLevel.Critical,
        "{Vendor} ACCOUNT is unusable ({Code}): {Body} — this account serves ALL tenants, so every render on this instance fails until its balance or API key is restored. No tenant action can help; tenants are charged and automatically refunded per attempt."
    )]
    private partial void LogVendorAccountUnusable(string vendor, int code, string body);

    [LoggerMessage(LogLevel.Error, "{Vendor}: request to {ModelId} for {Step} threw.")]
    private partial void LogRequestError(Exception exception, string vendor, string modelId, string step);

    [LoggerMessage(
        LogLevel.Warning,
        "{Vendor}: poll for {ModelId} ({Step}, task {TaskId}) threw; retrying until deadline."
    )]
    private partial void LogPollError(Exception exception, string vendor, string modelId, string step, string taskId);

    [LoggerMessage(LogLevel.Error, "{Vendor}: request to {ModelId} for {Step} (task {TaskId}) timed out.")]
    private partial void LogTimedOut(string vendor, string modelId, string step, string taskId);

    [LoggerMessage(LogLevel.Error, "{Vendor}: {ModelId} for {Step} (task {TaskId}) failed with {Code}: {Message}")]
    private partial void LogProviderFailed(
        string vendor,
        string modelId,
        string step,
        string taskId,
        string code,
        string message
    );

    [LoggerMessage(LogLevel.Error, "{Vendor}: {ModelId} for {Step} (task {TaskId}) completed with no image.")]
    private partial void LogCompletedWithoutImage(string vendor, string modelId, string step, string taskId);

    [LoggerMessage(
        LogLevel.Warning,
        "{Vendor}: submit to {ModelId} for {Step} was rejected (attempt {Attempt}); retrying once — a rejected submit never entered the queue, so nothing was billed."
    )]
    private partial void LogSubmitRejectedRetrying(string vendor, string modelId, string step, int attempt);
}
