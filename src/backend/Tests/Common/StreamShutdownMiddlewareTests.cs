using KuyumSmart.Api.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;

namespace KuyumSmart.Tests.Common;

/// <summary>
/// A Server-Sent Events stream runs until its client leaves, so the server stopping has to end it too — or a
/// deploy waits out IIS's shutdown limit on every open stream. Every other request keeps draining.
/// </summary>
public class StreamShutdownMiddlewareTests
{
    [Fact]
    public async Task AStream_IsCancelled_WhenTheServerStops()
    {
        using var lifetime = new StoppableLifetime();
        var cancelled = false;

        await Middleware(
                lifetime,
                context =>
                {
                    lifetime.Stop();
                    cancelled = context.RequestAborted.IsCancellationRequested;
                }
            )
            .InvokeAsync(Request("text/event-stream"));

        Assert.True(cancelled);
    }

    [Fact]
    public async Task AnyOtherRequest_KeepsDraining_WhenTheServerStops()
    {
        using var lifetime = new StoppableLifetime();
        var cancelled = true;

        await Middleware(
                lifetime,
                context =>
                {
                    lifetime.Stop();
                    cancelled = context.RequestAborted.IsCancellationRequested;
                }
            )
            .InvokeAsync(Request("application/json"));

        Assert.False(cancelled);
    }

    /// <summary>The linked token dies with the request; nothing after it may keep reading it.</summary>
    [Fact]
    public async Task TheRequestsOwnToken_IsBackOnceTheStreamEnds()
    {
        var context = Request("text/event-stream");
        var own = context.RequestAborted;

        using var lifetime = new StoppableLifetime();
        await Middleware(lifetime, _ => { }).InvokeAsync(context);

        Assert.Equal(own, context.RequestAborted);
    }

    private static StreamShutdownMiddleware Middleware(IHostApplicationLifetime lifetime, Action<HttpContext> endpoint) =>
        new(
            context =>
            {
                endpoint(context);
                return Task.CompletedTask;
            },
            lifetime
        );

    private static DefaultHttpContext Request(string accept)
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.Accept = accept;
        return context;
    }

    private sealed class StoppableLifetime : IHostApplicationLifetime, IDisposable
    {
        private readonly CancellationTokenSource _stopping = new();

        public CancellationToken ApplicationStarted => CancellationToken.None;
        public CancellationToken ApplicationStopping => _stopping.Token;
        public CancellationToken ApplicationStopped => CancellationToken.None;

        public void StopApplication() => _stopping.Cancel();

        public void Stop() => StopApplication();

        public void Dispose() => _stopping.Dispose();
    }
}
