using KuyumSmart.Api.Extensions;
using KuyumSmart.Application;
using KuyumSmart.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// Who reaches DHL's export, and how large a report it takes: the owner turns it on or off; every tenant role uploads
/// it, as every role records a shipment today.
/// </summary>
/// <remarks>
/// The route table is the one startup builds (<see cref="WebApplicationExtensions.MapEndpoints"/> over the services
/// <c>Program</c> registers), as <c>AccountRoutesTests</c> reads it; the host is never started and no database is opened.
/// </remarks>
public class DhlRoutesTests
{
    private const string Upload = "/api/order-tracking/dhl/uploads";

    private static readonly Lazy<Task<RouteEndpoint[]>> Routes = new(MapAsync);

    private static WebApplication App()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.Configuration.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                // Never opened: building the route table resolves no DbContext.
                ["ConnectionStrings:TestConnection"] = "Server=127.0.0.1,1;Database=never-opened;Encrypt=false",
            }
        );
        builder.Services.AddApplication().AddInfrastructure(builder.Configuration, builder.Environment);
        builder.Services.AddSecurity();
        builder.Services.AddRateLimiting();
        builder.Services.AddJsonDefaults();
        builder.Services.AddOpenApiWithSecurity();
        return builder.Build();
    }

    private static async Task<RouteEndpoint[]> MapAsync()
    {
        await using var app = App();
        app.MapEndpoints(typeof(KuyumSmart.Api.Endpoints.OrderTracking).Assembly);

        return
        [
            .. ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints).OfType<RouteEndpoint>(),
        ];
    }

    private static async Task<string[]> PoliciesOfAsync(string method, string route)
    {
        var endpoint = Assert.Single(
            await Routes.Value,
            e =>
                e.RoutePattern.RawText?.TrimEnd('/') == route
                && e.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.Contains(method)
        );
        Assert.Null(endpoint.Metadata.GetMetadata<IAllowAnonymous>());
        return [.. endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(a => a.Policy).OfType<string>()];
    }

    [Fact]
    public async Task TheSwitch_IsTheOwners()
    {
        Assert.Equal(
            [SecurityExtensions.TenantAdminPolicy],
            await PoliciesOfAsync(HttpMethods.Put, "/api/order-tracking/dhl-export")
        );
    }

    [Fact]
    public async Task TheUpload_IsEveryTenantRoles()
    {
        Assert.Equal([SecurityExtensions.AnyTenantRolePolicy], await PoliciesOfAsync(HttpMethods.Post, Upload));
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
        Assert.Equal([SecurityExtensions.AnyTenantRolePolicy], await PoliciesOfAsync(method, route));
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
        await using var app = App();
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
