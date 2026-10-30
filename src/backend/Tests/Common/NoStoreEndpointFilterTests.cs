using KuyumSmart.Api.Common;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace KuyumSmart.Tests.Common;

/// <summary>
/// An answer that carries a person's identity or the photo of their ID is not kept by the browser: a tenant's counter phone is
/// shared, and the file would sit in its cache after the owner has gone.
/// </summary>
public class NoStoreEndpointFilterTests
{
    private static async Task<(object? Result, string? CacheControl)> Call()
    {
        var http = new DefaultHttpContext();

        var result = await new NoStoreEndpointFilter().InvokeAsync(
            new DefaultEndpointFilterInvocationContext(http),
            _ => ValueTask.FromResult<object?>(Results.Ok())
        );

        return (result, http.Response.Headers.CacheControl.ToString());
    }

    [Fact]
    public async Task TheAnswer_IsNotStored_AndTheEndpointStillAnswers()
    {
        var (result, cacheControl) = await Call();

        Assert.Equal("no-store", cacheControl);
        Assert.IsType<Ok>(result);
    }

    [Fact]
    public async Task TheHeader_IsSetBeforeTheEndpointRuns_SoAFileResultCarriesIt()
    {
        string? seenByTheEndpoint = null;
        var http = new DefaultHttpContext();

        await new NoStoreEndpointFilter().InvokeAsync(
            new DefaultEndpointFilterInvocationContext(http),
            _ =>
            {
                seenByTheEndpoint = http.Response.Headers.CacheControl.ToString();
                return ValueTask.FromResult<object?>(Results.Ok());
            }
        );

        Assert.Equal("no-store", seenByTheEndpoint);
    }
}
