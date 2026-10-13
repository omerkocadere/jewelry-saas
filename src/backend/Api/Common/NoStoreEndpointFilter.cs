using Microsoft.Net.Http.Headers;

namespace KuyumSmart.Api.Common;

/// <summary>Tells the browser not to keep the answer: for an endpoint that returns a person's identity or the photo of their
/// ID document.</summary>
/// <remarks>Set before the endpoint runs, so a file result carries it too. `no-store` and not `private`: a counter phone is
/// shared, and the point is that nothing of the answer is left in its cache after whoever asked has gone.</remarks>
public sealed class NoStoreEndpointFilter : IEndpointFilter
{
    public ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        context.HttpContext.Response.Headers[HeaderNames.CacheControl] = "no-store";
        return next(context);
    }
}
