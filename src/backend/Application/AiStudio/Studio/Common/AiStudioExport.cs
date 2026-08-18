namespace KuyumSmart.Application.AiStudio.Studio.Common;

/// <summary>
/// The ONE format an asset leaves the product in, declared once so the encoder, the download metadata and the
/// endpoint's OpenAPI content type cannot disagree. Each of those three used to spell it out for itself, and the
/// endpoint's own comment records what a stale declaration costs: a wrong content type sends the generated client
/// down its Accept-header branch and hands the caller a string where bytes were expected.
/// <para>JPEG, because the file leaves our world: print shops, marketplace upload validators and pre-2022 desktop
/// editors still turn <c>.webp</c> away, while every one of them takes JPEG — and on a photograph the two are
/// visual equals. See <c>JpegEncoding</c> for the encode itself.</para>
/// </summary>
public static class AiStudioExport
{
    /// <summary>Media type of an exported asset. Also the endpoint's declared OpenAPI response content type.</summary>
    public const string ContentType = "image/jpeg";

    /// <summary>Extension matching <see cref="ContentType"/>, including the dot.</summary>
    public const string FileExtension = ".jpg";

    /// <summary>Download file name for a library asset: a branded prefix plus the asset row id and nothing else,
    /// so a jeweler can hand a downloaded file back and it resolves to exactly one library row.</summary>
    public static string FileNameFor(int assetId) => $"kuyumsmart-ai-{assetId}{FileExtension}";
}
