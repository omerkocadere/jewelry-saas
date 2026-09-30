namespace KuyumSmart.Api.Middleware;

/// <summary>Ends a Server-Sent Events request when the server stops, not only when its client leaves.</summary>
/// <remarks>
/// <para><b>A stream never finishes on its own.</b> It runs until its client goes, and the request's own
/// token fires only then — so without the server's stopping token every open stream (the notification
/// bell, a QR scan session, a price board) held a deploy or an app-pool recycle until IIS's shutdown limit
/// (up to 90 s) ran out.</para>
///
/// <para><b>Linked here, once, for every request that asks for a stream</b> — <c>Accept:
/// text/event-stream</c>, which every <c>EventSource</c> sends — so no SSE endpoint has to remember it:
/// the endpoint's own <see cref="CancellationToken"/>, and the stream it returns, read the linked token.
/// Every other request keeps draining normally at shutdown, which is the point of a graceful stop.</para>
/// </remarks>
public sealed class StreamShutdownMiddleware(RequestDelegate next, IHostApplicationLifetime lifetime)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (!AsksForStream(context.Request))
        {
            await next(context);
            return;
        }

        var requestAborted = context.RequestAborted;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(requestAborted, lifetime.ApplicationStopping);
        context.RequestAborted = linked.Token;

        try
        {
            await next(context);
        }
        finally
        {
            // Nothing after this middleware may hold the linked token past its disposal.
            context.RequestAborted = requestAborted;
        }
    }

    private static bool AsksForStream(HttpRequest request) =>
        request
            .GetTypedHeaders()
            .Accept.Any(accept => accept.MediaType.Equals("text/event-stream", StringComparison.OrdinalIgnoreCase));
}
