namespace KuyumSmart.Application.OrderTracking.Common;

/// <summary>
/// A product picture's address on ikas's public image host: <c>cdn.myikas.com/images/{merchant}/{image}/image_{size}.webp</c>,
/// verified 2026-10-15 (200, image/webp). Public on purpose — the web shop shows the same pictures to anyone — so the
/// panel links to them rather than copying them.
/// </summary>
public static class IkasImages
{
    /// <summary>The list's thumbnail.</summary>
    public const int Thumbnail = 180;

    /// <summary>A picture large enough to read the letters on a piece.</summary>
    public const int Full = 1080;

    public static string? Url(string? merchantId, string? imageId, int size) =>
        merchantId is null || imageId is null
            ? null
            : $"https://cdn.myikas.com/images/{merchantId}/{imageId}/image_{size}.webp";
}
