using System.Security.Claims;
using KuyumSmart.Api.Extensions;
using KuyumSmart.Application;
using KuyumSmart.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>
/// The route table startup builds, for the tests of who reaches which route: every endpoint group the API assembly
/// holds, mapped by the same <see cref="WebApplicationExtensions.MapEndpoints"/> over the services <c>Program</c>
/// registers. The host is never started, so no port is bound and no database is opened; the connection string only
/// has to be there.
/// </summary>
/// <remarks>
/// One table is built for the whole test run and kept with the app that mapped it: the policy provider and the
/// authorization service a question about a role is put to are that app's own. A test that builds its own pipeline
/// (a middleware before the endpoints) takes a fresh app from <see cref="CreateApp"/> and disposes it.
/// </remarks>
internal static class RouteTable
{
    private sealed record Mapped(WebApplication App, RouteEndpoint[] Endpoints);

    private static readonly Lazy<Mapped> Table = new(MapOnce);

    /// <summary>An app with the services <c>Program</c> registers, neither mapped nor started.</summary>
    public static WebApplication CreateApp()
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

    private static Mapped MapOnce()
    {
        // Not disposed: it stays for the run, and is never started.
        var app = CreateApp();
        app.MapEndpoints(typeof(KuyumSmart.Api.Endpoints.OrderTracking).Assembly);
        return new Mapped(
            app,
            [.. ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints).OfType<RouteEndpoint>()]
        );
    }

    /// <summary>Every endpoint the API maps.</summary>
    public static Task<RouteEndpoint[]> MapAsync() => Task.FromResult(Table.Value.Endpoints);

    /// <summary>The one endpoint that answers this method on this route pattern, as it is written (<c>{id:int}</c> included).</summary>
    public static async Task<RouteEndpoint> EndpointAsync(string method, string route)
    {
        var endpoint = Assert.Single(
            await MapAsync(),
            e =>
                e.RoutePattern.RawText?.TrimEnd('/') == route
                && e.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.Contains(method)
        );
        Assert.Null(endpoint.Metadata.GetMetadata<IAllowAnonymous>());
        return endpoint;
    }

    /// <summary>The names of the policies the route asks for; it is never anonymous.</summary>
    public static async Task<string[]> PoliciesOfAsync(string method, string route) =>
        [
            .. (await EndpointAsync(method, route))
                .Metadata.GetOrderedMetadata<IAuthorizeData>()
                .Select(a => a.Policy)
                .OfType<string>(),
        ];

    /// <summary>
    /// Whether a caller holding only this role passes what the route asks, as the authorization middleware decides it:
    /// the endpoint's metadata combined into one policy by the app's provider, then put to the app's authorization service.
    /// </summary>
    public static async Task<bool> RoleReachesAsync(string role, string method, string route)
    {
        var endpoint = await EndpointAsync(method, route);
        using var scope = Table.Value.App.Services.CreateScope();
        var policy = await AuthorizationPolicy.CombineAsync(
            scope.ServiceProvider.GetRequiredService<IAuthorizationPolicyProvider>(),
            endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>()
        );
        Assert.NotNull(policy);
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, role)], "Test"));
        var result = await scope
            .ServiceProvider.GetRequiredService<IAuthorizationService>()
            .AuthorizeAsync(user, policy);
        return result.Succeeded;
    }
}
