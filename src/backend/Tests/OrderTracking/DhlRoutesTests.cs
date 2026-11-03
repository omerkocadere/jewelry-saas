using KuyumSmart.Api.Extensions;
using KuyumSmart.Application;
using KuyumSmart.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// Who reaches DHL's export: the owner turns it on or off; every tenant role uploads it, as every role records a
/// shipment today.
/// </summary>
/// <remarks>
/// The route table is the one startup builds (<see cref="WebApplicationExtensions.MapEndpoints"/> over the services
/// <c>Program</c> registers), as <c>AccountRoutesTests</c> reads it; the host is never started and no database is opened.
/// </remarks>
public class DhlRoutesTests
{
    private static readonly Lazy<Task<RouteEndpoint[]>> Routes = new(MapAsync);

    private static async Task<RouteEndpoint[]> MapAsync()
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

        await using var app = builder.Build();
        app.MapEndpoints(typeof(KuyumSmart.Api.Endpoints.OrderTracking).Assembly);

        return [.. ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints).OfType<RouteEndpoint>()];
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
        Assert.Equal(
            [SecurityExtensions.AnyTenantRolePolicy],
            await PoliciesOfAsync(HttpMethods.Post, "/api/order-tracking/dhl/uploads")
        );
    }
}
