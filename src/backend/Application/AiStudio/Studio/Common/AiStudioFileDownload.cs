namespace KuyumSmart.Application.AiStudio.Studio.Common;

/// <summary>
/// Internal result of an asset export: the (optionally resized) image as a seekable, position-0 stream plus
/// the download metadata the endpoint needs to stream it back. Not exposed in the OpenAPI surface — the
/// endpoint maps it to a file. Ownership of <see cref="Content"/> transfers to the endpoint, which hands it to
/// <c>Results.File</c>; ASP.NET disposes it once the response is written, so no caller buffers or copies it.
/// </summary>
public sealed record AiStudioFileDownload(Stream Content, string FileName, string ContentType);
