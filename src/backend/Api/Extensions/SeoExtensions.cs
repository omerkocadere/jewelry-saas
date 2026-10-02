using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace KuyumSmart.Api.Extensions;

/// <summary>
/// Serves a route-specific &lt;title&gt;/&lt;meta description&gt; for a handful of public,
/// unauthenticated SPA entry points, ahead of the SPA fallback that otherwise returns the same
/// generic <c>wwwroot/index.html</c> for every path. The Angular Router's per-route
/// <c>title:</c> only updates <c>document.title</c> after the bundle loads and the route
/// resolves, so a crawler reading the raw HTTP response never sees it.
/// </summary>
public static partial class SeoExtensions
{
    private static readonly Dictionary<string, (string Title, string Description)> RouteOverrides = new(
        StringComparer.OrdinalIgnoreCase
    )
    {
        ["/login"] = ("Giriş Yap – KuyumSmart", "KuyumSmart hesabınıza giriş yapın."),
        ["/register"] = ("Kayıt Ol – KuyumSmart", "KuyumSmart için yeni hesap oluşturun."),
    };

    // The Angular build strips the XHTML-style self-closing slash from void elements, so this
    // matches both `<meta ... content="x" />` (source) and `<meta ... content="x">` (built output)
    // rather than pinning to one exact serialization.
    [GeneratedRegex("<title>[^<]*</title>")]
    private static partial Regex TitleTagRegex();

    [GeneratedRegex("""<meta name="description" content="[^"]*"\s*/?>""")]
    private static partial Regex DescriptionTagRegex();

    // Keyed by route: each entry is the fully title/meta-rewritten page, computed once and reused
    // for every later hit on that route instead of re-running both regexes per request.
    private static readonly ConcurrentDictionary<string, Task<string?>> RenderedPages = new(
        StringComparer.OrdinalIgnoreCase
    );

    /// <summary>Must run before <c>MapFallbackToFile("index.html")</c>.</summary>
    public static WebApplication UseSeoTitleOverrides(this WebApplication app)
    {
        app.Use(
            async (context, next) =>
            {
                var path = context.Request.Path.Value;
                if (
                    path is not null
                    && HttpMethods.IsGet(context.Request.Method)
                    && RouteOverrides.TryGetValue(path, out var seo)
                )
                {
                    var html = await RenderedPages.GetOrAdd(path, _ => RenderPageAsync(app.Environment, seo));
                    if (html is not null)
                    {
                        // It is index.html under another title, and goes stale with it on a deploy.
                        SpaHostingExtensions.Revalidate(context.Response);
                        context.Response.ContentType = "text/html; charset=utf-8";
                        await context.Response.WriteAsync(html);
                        return;
                    }
                }

                await next();
            }
        );

        return app;
    }

    private static async Task<string?> RenderPageAsync(IWebHostEnvironment environment, (string Title, string Description) seo)
    {
        // wwwroot/index.html is absent in local dev when the backend runs standalone
        // (Angular's own dev server serves the SPA instead) — fall through to next() then.
        var path = Path.Combine(environment.WebRootPath, "index.html");
        if (!File.Exists(path))
            return null;

        var html = await File.ReadAllTextAsync(path);
        var rewritten = TitleTagRegex().Replace(html, $"<title>{seo.Title}</title>");
        return DescriptionTagRegex().Replace(rewritten, $"""<meta name="description" content="{seo.Description}">""");
    }
}
