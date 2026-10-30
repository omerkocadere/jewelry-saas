using System.Net;
using System.Text;

namespace KuyumSmart.Infrastructure.Services.Marketplace.Ikas;

/// <summary>
/// An invoice's PDF from what ikas's <c>downloadOrderInvoice</c> hands back — an https URL on one of ikas's own hosts, or
/// the file itself as base64. ikas's docs say neither; both are handled, and only a real PDF comes out.
/// </summary>
/// <remarks>
/// A typed <see cref="HttpClient"/> of its own, registered never to follow a redirect by itself: a URL is fetched only on
/// <see cref="IkasOptions.InvoiceHostSuffixes"/>, over https, without the tenant's token, size-capped — and every hop of a
/// redirect passes the same check as the first, here.
/// </remarks>
internal sealed partial class IkasInvoiceFiles(
    HttpClient httpClient,
    IOptions<IkasOptions> options,
    ILogger<IkasInvoiceFiles> logger
)
{
    /// <summary>
    /// The redirects followed. A file host bouncing to its CDN takes one, two at most; three leaves room for one more, and
    /// past that it is a loop or a detour.
    /// </summary>
    private const int MaxRedirects = 3;

    private readonly IkasOptions _options = options.Value;

    /// <summary>The PDF the answer holds or points at; null for anything else — a stranger's host, too big, not a PDF.</summary>
    public async Task<byte[]?> ReadAsync(string answer, CancellationToken cancellationToken)
    {
        var content =
            Uri.TryCreate(answer, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https"
                ? await FetchAsync(uri, cancellationToken)
                : DecodeBase64(answer);

        return content is not null && IsPdf(content) ? content : null;
    }

    /// <summary>The invoice number as a file name, with anything a file system or a header could choke on replaced.</summary>
    public static string FileName(string invoiceNumber)
    {
        var safe = new StringBuilder(invoiceNumber.Length);
        foreach (var c in invoiceNumber)
            safe.Append(char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '_');
        return (safe.Length > 0 ? safe.ToString() : "invoice") + ".pdf";
    }

    private async Task<byte[]?> FetchAsync(Uri uri, CancellationToken cancellationToken)
    {
        try
        {
            for (var hop = 0; hop <= MaxRedirects; hop++)
            {
                if (uri.Scheme != Uri.UriSchemeHttps || !IsAllowedHost(uri.Host))
                {
                    LogHostRefused(uri.Host);
                    return null;
                }

                using var response = await httpClient.GetAsync(
                    uri,
                    HttpCompletionOption.ResponseHeadersRead,
                    cancellationToken
                );
                if (IsRedirect(response.StatusCode) && response.Headers.Location is { } location)
                {
                    uri = location.IsAbsoluteUri ? location : new Uri(uri, location);
                    continue;
                }

                if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > _options.MaxInvoiceBytes)
                    return null;

                await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
                using var buffer = new MemoryStream();
                var chunk = new byte[81920];
                int read;
                while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
                {
                    if (buffer.Length + read > _options.MaxInvoiceBytes)
                        return null;
                    await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
                }

                return buffer.ToArray();
            }

            return null;
        }
        catch (Exception ex) when (IkasAdminApi.IsTransportFault(ex, cancellationToken))
        {
            LogUnavailable("invoiceFile", null, ex);
            return null;
        }
    }

    private static bool IsRedirect(HttpStatusCode status) => (int)status is >= 300 and < 400;

    private bool IsAllowedHost(string host) =>
        _options.InvoiceHostSuffixes.Any(suffix =>
            host.Equals(suffix, StringComparison.OrdinalIgnoreCase)
            || host.EndsWith("." + suffix, StringComparison.OrdinalIgnoreCase)
        );

    private byte[]? DecodeBase64(string value)
    {
        // A data URL ("data:application/pdf;base64,…") or the bare base64.
        var comma = value.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ? value.IndexOf(',') : -1;
        var payload = comma >= 0 ? value[(comma + 1)..] : value;
        if (payload.Length > _options.MaxInvoiceBytes / 3 * 4 + 4)
            return null;

        var bytes = new byte[payload.Length];
        return Convert.TryFromBase64String(payload, bytes, out var written) ? bytes[..written] : null;
    }

    private static bool IsPdf(byte[] content) => content.AsSpan().StartsWith("%PDF-"u8);

    // The wire's own message, so one query in the logs finds every ikas outage, the invoice host's included.
    [LoggerMessage(Level = LogLevel.Warning, Message = "ikas {Operation} unavailable (HTTP {Status})")]
    private partial void LogUnavailable(string operation, int? status, Exception? exception);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "ikas invoice URL on host {Host} refused — not an allowed invoice host"
    )]
    private partial void LogHostRefused(string host);
}
