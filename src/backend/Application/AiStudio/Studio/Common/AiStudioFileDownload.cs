namespace KuyumSmart.Application.AiStudio.Studio.Common;

/// <summary>
/// Internal result of an asset export: the (optionally resized) image bytes plus the download metadata the
/// endpoint needs to stream them back. Not exposed in the OpenAPI surface — the endpoint maps it to a file.
/// </summary>
public sealed record AiStudioFileDownload(byte[] Content, string FileName, string ContentType);
