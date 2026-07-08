using System.Diagnostics;
using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Infrastructure.Services.Images;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Processing;

namespace KuyumSmart.Infrastructure.Services.AiStudio;

/// <summary>
/// Dev/staging placeholder. Background removal is a no-op (returns the source unchanged);
/// each variation applies a distinct hue shift so outputs are visually distinguishable.
/// Replaced by FalAiImageProvider via config — no caller changes needed.
/// Registered as a typed client, so it receives a factory-managed, pooled <see cref="HttpClient"/>.
/// </summary>
public sealed class StubAiImageProvider(HttpClient httpClient) : IAiImageProvider
{
    // Every real provider call (fal.ai) takes several seconds — a stub that answers instantly makes the
    // polling UI (spinners, skeletons, the "queued → rendering" status ladder) look broken in dev/staging.
    // Floor each call at this latency so at least one poll tick is visible. Kept minimal (a job pays this
    // floor TWICE — background removal, then render — so ~1s per job total) because local/staging is an
    // iteration loop, not a fidelity target; the frontend's first poll (~1.5s) is what the user actually
    // waits on, so anything above that just wastes the developer's time.
    private static readonly TimeSpan MinimumLatency = TimeSpan.FromMilliseconds(500);

    public async Task<Result<Stream>> RemoveBackgroundAsync(string imageUrl, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();

        // Dummy: download and return as-is — no actual background removal.
        var ms = new MemoryStream();
        await using var network = await httpClient.GetStreamAsync(imageUrl, cancellationToken);
        await network.CopyToAsync(ms, cancellationToken);
        ms.Position = 0;

        await DelayToMinimumLatencyAsync(stopwatch, cancellationToken);
        return Result.Success<Stream>(ms);
    }

    public async Task<IReadOnlyList<Result<Stream>>> GenerateVariationsAsync(
        IReadOnlyList<ProviderImageInput> imageInputs,
        IReadOnlyList<RenderSpec> specs,
        CancellationToken cancellationToken
    )
    {
        var stopwatch = Stopwatch.StartNew();

        // Stub tints the first (primary) input once per spec; extra inputs (reference / multi-product) are ignored offline.
        using var source = await LoadInputAsync(imageInputs[0], cancellationToken);

        var outputs = new List<Result<Stream>>(specs.Count);
        for (var i = 0; i < specs.Count; i++)
        {
            var spec = specs[i];
            // The real fal edit models are TOLD the channel's aspect ratio and generate directly in that shape
            // (RenderSpec.Width/Height doc) — a landscape upload rendered for a vertical channel (e.g. Reels)
            // genuinely comes back portrait. The stub has no generative model to do that, so it fakes the same
            // outcome with a center-crop to the exact target size: without it, local/staging testing shows the
            // SOURCE's shape regardless of the picked channel, which is misleading (and doesn't exercise the
            // frontend's channel-aspect display at all).
            using var variant = source.Clone(ctx =>
                ctx.Hue(60f * (i + 1))
                    .Brightness(1f + 0.1f * (i + 1))
                    .Resize(new ResizeOptions { Mode = ResizeMode.Crop, Size = new Size(spec.Width, spec.Height) })
            );
            // Same quality contract as the real provider: stored variations use the SourceQuality (Q90) baseline.
            var ms = await WebpEncoding.EncodeAsync(variant, WebpEncoding.SourceQuality, cancellationToken);
            outputs.Add(Result.Success<Stream>(ms));
        }

        await DelayToMinimumLatencyAsync(stopwatch, cancellationToken);
        return outputs;
    }

    public async Task<Result<Stream>> UpscaleAsync(string imageUrl, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();

        // Dummy Print/4K: download the source (playing fal's role — the runner hands over a presigned URL)
        // and do a plain ×2 bicubic resize, so the dev flow visibly produces a larger master without any
        // provider round-trip. Content is preserved exactly — same contract as the real upscaler.
        using var source = await LoadInputAsync(new ProviderImageInput.Url(imageUrl), cancellationToken);
        using var upscaled = source.Clone(ctx => ctx.Resize(source.Width * 2, source.Height * 2));

        // Same quality contract as the real upscaler: the print master stores at PrintQuality (Q95).
        var ms = await WebpEncoding.EncodeAsync(upscaled, WebpEncoding.PrintQuality, cancellationToken);

        await DelayToMinimumLatencyAsync(stopwatch, cancellationToken);
        return Result.Success<Stream>(ms);
    }

    /// <summary>Materializes a provider input offline: URL inputs are downloaded (the callers send stored
    /// objects by presigned URL and the stub plays fal's role in fetching them); in-memory inputs load
    /// directly from their stream (which stays owned by the caller).</summary>
    private async Task<Image> LoadInputAsync(ProviderImageInput input, CancellationToken cancellationToken)
    {
        if (input is ProviderImageInput.InMemory(var stream, _))
        {
            stream.Position = 0;
            return await Image.LoadAsync(stream, cancellationToken);
        }

        var url = ((ProviderImageInput.Url)input).Value;
        await using var network = await httpClient.GetStreamAsync(url, cancellationToken);
        return await Image.LoadAsync(network, cancellationToken);
    }

    /// <summary>Tops up the elapsed time to <see cref="MinimumLatency"/> — a no-op once real work already
    /// exceeds the floor, so the delay never stacks on top of genuinely slow local processing.</summary>
    private static async Task DelayToMinimumLatencyAsync(Stopwatch stopwatch, CancellationToken cancellationToken)
    {
        var remaining = MinimumLatency - stopwatch.Elapsed;
        if (remaining > TimeSpan.Zero)
            await Task.Delay(remaining, cancellationToken);
    }
}
