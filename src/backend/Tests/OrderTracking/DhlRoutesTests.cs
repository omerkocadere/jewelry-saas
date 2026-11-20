using KuyumSmart.Api.Extensions;
using KuyumSmart.Tests.TestSupport;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// Who reaches DHL's export, and how large a report it takes: the owner turns it on or off; every tenant role uploads
/// it, as every role records a shipment today.
/// </summary>
/// <remarks>
/// The route table is the one startup builds (<see cref="RouteTable"/>); the host is never started and no database is opened.
/// </remarks>
public class DhlRoutesTests
{
    private const string Upload = "/api/order-tracking/dhl/uploads";

    [Fact]
    public async Task TheSwitch_IsTheOwners()
    {
        Assert.Equal(
            [SecurityExtensions.TenantAdminPolicy],
            await RouteTable.PoliciesOfAsync(HttpMethods.Put, "/api/order-tracking/dhl-export")
        );
    }

    [Fact]
    public async Task TheUpload_IsEveryTenantRoles()
    {
        Assert.Equal(
            [SecurityExtensions.AnyTenantRolePolicy],
            await RouteTable.PoliciesOfAsync(HttpMethods.Post, Upload)
        );
    }

    /// <summary>The Kargolar page's reads and ties are the counter's: whoever uploads the report ties what it left over.</summary>
    [Theory]
    [InlineData("GET", "/api/order-tracking/dhl/parcels")]
    [InlineData("GET", "/api/order-tracking/dhl/parcels/export")]
    [InlineData("GET", "/api/order-tracking/dhl/parcels/{id:int}/suggestions")]
    [InlineData("GET", "/api/order-tracking/dhl/counts")]
    [InlineData("GET", "/api/order-tracking/dhl/uploads")]
    [InlineData("GET", "/api/order-tracking/dhl/uploads/last")]
    [InlineData("PUT", "/api/order-tracking/dhl/parcels/{id:int}/orders")]
    [InlineData("DELETE", "/api/order-tracking/dhl/parcels/{id:int}/orders")]
    public async Task TheKargolarPage_IsEveryTenantRoles(string method, string route)
    {
        Assert.Equal([SecurityExtensions.AnyTenantRolePolicy], await RouteTable.PoliciesOfAsync(method, route));
    }

    /// <summary>The server's body limit as the request reaches it — what routing set it to for the matched endpoint.</summary>
    private sealed class BodyLimit : IHttpMaxRequestBodySizeFeature
    {
        public bool IsReadOnly => false;

        public long? MaxRequestBodySize { get; set; } = 30_000_000;
    }

    /// <summary>
    /// A report larger than 10 MB is refused before it is read: routing lowers the server's 30 MB limit for the upload
    /// alone. Read off the real pipeline — routing, then a stop before the endpoint runs.
    /// </summary>
    [Fact]
    public async Task TheUpload_TakesAtMostTenMegabytes()
    {
        await using var app = RouteTable.CreateApp();
        app.UseRouting();
        long? limit = null;
        app.Use(
            (HttpContext http, RequestDelegate _) =>
            {
                limit = http.Features.Get<IHttpMaxRequestBodySizeFeature>()!.MaxRequestBodySize;
                return Task.CompletedTask;
            }
        );
        app.MapEndpoints(typeof(KuyumSmart.Api.Endpoints.OrderTracking).Assembly);
        var pipeline = ((IApplicationBuilder)app).Build();

        using var scope = app.Services.CreateScope();
        var http = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        http.Request.Method = HttpMethods.Post;
        http.Request.Path = Upload;
        http.Features.Set<IHttpMaxRequestBodySizeFeature>(new BodyLimit());
        await pipeline(http);

        Assert.Equal(KuyumSmart.Api.Endpoints.OrderTracking.DhlUploadMaxBytes, limit);
        Assert.Equal(10 * 1024 * 1024, limit);
    }
}
