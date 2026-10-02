using System.Text.RegularExpressions;
using Microsoft.Net.Http.Headers;

namespace KuyumSmart.Api.Extensions;

/// <summary>
/// Serves the Angular build in <c>wwwroot</c>, telling the browser how long each file may be kept.
/// </summary>
/// <remarks>
/// A file sent with no <c>Cache-Control</c> is not "ask again next time": a browser keeps it for a
/// tenth of its age since <c>Last-Modified</c>. So a deploy left phones on the previous
/// <c>index.html</c> — the previous app — for hours, and a screen shipped with new translation keys
/// printed them raw until the cached <c>assets/i18n/*.json</c> aged out. The split is Angular's own:
/// a bundle whose name carries its content hash is never fetched twice, and every other file is
/// revalidated on each load, which costs a 304 against its <c>ETag</c> when nothing changed.
/// </remarks>
public static partial class SpaHostingExtensions
{
    // `outputHashing: all` names every bundle `{kind}-{hash}.{js|css}` at the root, and every file it
    // copies out of a stylesheet into `media/` by hash too. Files under `public/` keep their names.
    [GeneratedRegex(@"^/(?:(?:main|chunk|polyfills|styles|scripts|worker)-[\w-]{8,}\.(?:js|css)|media/.+)$")]
    private static partial Regex HashedPathRegex();

    private static readonly StaticFileOptions StaticFiles = new()
    {
        OnPrepareResponse = context =>
            context.Context.Response.Headers.CacheControl = HashedPathRegex().IsMatch(context.Context.Request.Path)
                ? "public, max-age=31536000, immutable"
                : CacheControlHeaderValue.NoCacheString,
    };

    /// <summary>The build's files, with <c>/</c> answered by <c>index.html</c>.</summary>
    public static WebApplication UseSpaStaticFiles(this WebApplication app)
    {
        app.UseDefaultFiles();
        app.UseStaticFiles(StaticFiles);
        return app;
    }

    /// <summary>
    /// <c>index.html</c> for every extensionless path no endpoint claimed — the Angular routes, opened
    /// directly or refreshed. The lowest-priority endpoint, <c>{*path:nonfile}</c>.
    /// </summary>
    public static WebApplication MapSpaFallback(this WebApplication app)
    {
        app.MapFallbackToFile("index.html", StaticFiles);
        return app;
    }

    /// <summary>For an HTML page written by hand rather than served from <c>wwwroot</c>.</summary>
    internal static void Revalidate(HttpResponse response) =>
        response.Headers.CacheControl = CacheControlHeaderValue.NoCacheString;
}
