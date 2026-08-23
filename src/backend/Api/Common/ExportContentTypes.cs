namespace KuyumSmart.Api.Common;

/// <summary>MIME types for the file-returning endpoints.</summary>
public static class ExportContentTypes
{
    public const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string Csv = "text/csv; charset=utf-8";
    public const string Pdf = "application/pdf";
    public const string Zpl = "application/zpl";

    /// <summary>
    /// What an export declares in OpenAPI when the concrete type is chosen at runtime by a
    /// <c>Format</c> query param.
    /// </summary>
    /// <remarks>
    /// One content type, deliberately. Declaring both xlsx and csv sends Orval down its Accept-header
    /// overload branch, which never consults the binary schema and types the response as
    /// <c>string</c> — the caller then has to bypass the generated client entirely.
    /// </remarks>
    public const string OctetStream = "application/octet-stream";
}
