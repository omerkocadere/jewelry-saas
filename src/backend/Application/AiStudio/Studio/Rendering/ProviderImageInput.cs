namespace KuyumSmart.Application.AiStudio.Studio.Rendering;

/// <summary>
/// One image input for a provider render call — a closed union of the two ways an input can exist:
/// <list type="bullet">
/// <item><see cref="Url"/> — the object is already in storage; the provider hands the URL straight to fal,
/// which downloads it itself. Zero bytes travel through our server and nothing is base64-inflated: this is
/// the ONLY correct shape for stored objects (edit sources, upscale sources, future style references).</item>
/// <item><see cref="InMemory"/> — the bytes exist nowhere but server memory (the cleaned cutout BiRefNet
/// just produced); the provider inlines them as a base64 data URI, the one unavoidable case.</item>
/// </list>
/// Modeling the distinction at the seam keeps every caller on the cheapest correct path by construction —
/// a stored object can no longer be silently downloaded and re-uploaded as a multi-MB request body.
/// <para>
/// Not every vendor accepts <see cref="InMemory"/>: kie.ai rejects a base64 data URI outright
/// (<c>image_urls file type not supported</c>), so the provider decides which shape a source travels in and a
/// model profile declares whether it can take inline bytes at all.
/// </para>
/// </summary>
public abstract record ProviderImageInput : IAsyncDisposable
{
    private ProviderImageInput() { } // closed union: the two nested shapes are the only implementations

    /// <summary>Releases whatever this shape owns. Lets a caller that receives an input whose shape it does not
    /// control — the prepared render source, which is a URL on the direct-edit path and bytes on the cutout
    /// path — write one unconditional <c>await using</c> instead of branching to dispose.</summary>
    public abstract ValueTask DisposeAsync();

    /// <summary>An externally fetchable URL (presigned S3 / signed CloudFront), valid for the call's duration.</summary>
    public sealed record Url(string Value) : ProviderImageInput
    {
        /// <summary>Nothing to release — the bytes live in storage, not here.</summary>
        public override ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    /// <summary>Server-memory-only bytes with their ACTUAL mime type (a vendor requires the declared mime to
    /// match). The stream is positioned at 0 and stays owned by the caller.</summary>
    public sealed record InMemory(Stream Stream, string MimeType) : ProviderImageInput
    {
        public override ValueTask DisposeAsync() => Stream.DisposeAsync();
    }
}
