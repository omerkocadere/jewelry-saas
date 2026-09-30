using KuyumSmart.Api.Middleware;

namespace KuyumSmart.Api.Extensions;

/// <summary>
/// Pipeline extension for ending Server-Sent Events streams when the server stops.
/// </summary>
public static class StreamShutdownExtensions
{
    /// <summary>
    /// Registers <see cref="StreamShutdownMiddleware"/>: a request that asks for <c>text/event-stream</c> is
    /// cancelled when the server stops, not only when its client leaves. Before the endpoints, so the
    /// endpoint's own token and the stream it returns both read the linked token.
    /// </summary>
    public static WebApplication UseStreamShutdown(this WebApplication app)
    {
        app.UseMiddleware<StreamShutdownMiddleware>();
        return app;
    }
}
