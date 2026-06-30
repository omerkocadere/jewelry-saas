using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Webp;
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
    public async Task<Result<Stream>> RemoveBackgroundAsync(string imageUrl, CancellationToken cancellationToken)
    {
        // Dummy: download and return as-is — no actual background removal.
        var ms = new MemoryStream();
        await using var network = await httpClient.GetStreamAsync(imageUrl, cancellationToken);
        await network.CopyToAsync(ms, cancellationToken);
        ms.Position = 0;
        return Result.Success<Stream>(ms);
    }

    public async Task<Result<IReadOnlyList<Stream>>> GenerateVariationsAsync(
        IReadOnlyList<Stream> imageInputs,
        IReadOnlyList<RenderSpec> specs,
        CancellationToken cancellationToken
    )
    {
        // Stub tints the first (primary) input once per spec; extra inputs (reference / multi-product) are ignored offline.
        var primary = imageInputs[0];
        primary.Position = 0;
        using var source = await Image.LoadAsync(primary, cancellationToken);

        var outputs = new List<Stream>(specs.Count);
        for (var i = 0; i < specs.Count; i++)
        {
            using var variant = source.Clone(ctx => ctx.Hue(60f * (i + 1)).Brightness(1f + 0.1f * (i + 1)));
            var ms = new MemoryStream();
            await variant.SaveAsWebpAsync(ms, new WebpEncoder { Quality = 90 }, cancellationToken);
            ms.Position = 0;
            outputs.Add(ms);
        }

        return Result.Success<IReadOnlyList<Stream>>(outputs);
    }
}
