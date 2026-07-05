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
/// </summary>
public abstract record ProviderImageInput
{
    private ProviderImageInput() { } // closed union: the two nested shapes are the only implementations

    /// <summary>An externally fetchable URL (presigned S3 / signed CloudFront), valid for the call's duration.</summary>
    public sealed record Url(string Value) : ProviderImageInput;

    /// <summary>Server-memory-only bytes with their ACTUAL mime type (fal requires the declared mime to match).
    /// The stream is positioned at 0 and stays owned by the caller.</summary>
    public sealed record InMemory(Stream Stream, string MimeType) : ProviderImageInput;
}
