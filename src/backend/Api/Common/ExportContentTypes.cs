using KuyumSmart.Application.Common.Helpers;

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

    /// <summary>
    /// The download for a <c>Format</c>-driven export: the right MIME type and the matching extension.
    /// </summary>
    /// <remarks>
    /// <para>The two travel together or the file is wrong, and each endpoint that spelled them out
    /// wrote the pair twice — once per branch — which is two chances per endpoint to hand a
    /// <c>.csv</c> name to a spreadsheet MIME type. Excel opens that and shows one column.</para>
    ///
    /// <para><see langword="null"/> means Excel: the query param is optional and a caller who omits
    /// it gets the workbook, which is what every export button asks for.</para>
    /// </remarks>
    public static IResult File(byte[] bytes, ExportFormat? format, string baseName) =>
        format == ExportFormat.Csv
            ? Results.File(bytes, Csv, $"{baseName}.csv")
            : Results.File(bytes, Xlsx, $"{baseName}.xlsx");
}
