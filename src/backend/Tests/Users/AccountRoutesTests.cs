using System.Reflection;
using KuyumSmart.Api.Common;
using KuyumSmart.Api.Extensions;
using KuyumSmart.Application;
using KuyumSmart.Infrastructure;
using KuyumSmart.Tests.TestSupport;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;

namespace KuyumSmart.Tests.Users;

/// <summary>
/// The account's routes are the app's own. ASP.NET Identity's bundle (<c>MapIdentityApi</c>) put a dozen more under
/// <c>/api/Users/identity</c> — forgotten-password, e-mail confirmation, two-factor, token refresh — that no screen
/// called, and that answered anyone who found them. The password change, the one the app used, is an endpoint of its
/// own.
/// </summary>
/// <remarks>
/// The route table is the one startup builds: every endpoint group the API assembly holds, mapped by the same
/// <see cref="WebApplicationExtensions.MapEndpoints"/> over the services <c>Program</c> registers. The host is never
/// started, so no port is bound and no database is opened; the connection string only has to be there.
/// </remarks>
public class AccountRoutesTests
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
        app.MapEndpoints(typeof(KuyumSmart.Api.Endpoints.Users).Assembly);

        return [.. ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints).OfType<RouteEndpoint>()];
    }

    private static string Describe(RouteEndpoint endpoint) =>
        $"{string.Join(",", endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? ["*"])} /{endpoint.RoutePattern.RawText?.TrimStart('/')}";

    [Fact]
    public async Task No_route_is_mapped_under_the_Identity_bundles_prefix()
    {
        var identityRoutes = (await Routes.Value)
            .Where(endpoint =>
                endpoint.RoutePattern.RawText?.TrimStart('/').StartsWith("api/Users/identity", StringComparison.OrdinalIgnoreCase)
                == true
            )
            .Select(Describe)
            .Order()
            .ToArray();

        Assert.True(
            identityRoutes.Length == 0,
            $"Mapped under /api/Users/identity: {string.Join(" | ", identityRoutes)}"
        );
    }

    /// <summary>
    /// The bundle's own handlers, wherever they might be mounted: a <c>MapIdentityApi</c> under any other prefix maps
    /// the same ten handlers, and each endpoint carries the method it runs.
    /// </summary>
    [Fact]
    public async Task No_handler_of_the_Identity_bundle_is_mapped_under_any_prefix()
    {
        var routes = await Routes.Value;
        // Every endpoint names its handler, so a route that hid one could not slip past the filter below.
        Assert.All(routes, endpoint => Assert.NotNull(endpoint.Metadata.GetMetadata<MethodInfo>()));

        var bundle = typeof(IdentityApiEndpointRouteBuilderExtensions).Assembly;
        var identityRoutes = routes
            .Where(endpoint => endpoint.Metadata.GetMetadata<MethodInfo>()!.DeclaringType?.Assembly == bundle)
            .Select(Describe)
            .Order()
            .ToArray();

        Assert.True(identityRoutes.Length == 0, $"Identity's own handlers are mapped: {string.Join(" | ", identityRoutes)}");
    }

    /// <summary>
    /// What <c>Program</c> maps beside the endpoint groups is not in the table above; no source in the backend calls
    /// <c>MapIdentityApi</c> at all.
    /// </summary>
    [Fact]
    public void Nothing_in_the_backend_maps_the_Identity_bundle()
    {
        var backend = Path.Combine(RepositoryRoot.Path, "src", "backend");
        var callers = Directory
            .EnumerateFiles(backend, "*.cs", SearchOption.AllDirectories)
            .Where(file =>
            {
                var relative = Path.GetRelativePath(backend, file).Replace(Path.DirectorySeparatorChar, '/');
                return !relative.StartsWith("Tests/", StringComparison.Ordinal)
                    && !relative.Contains("/bin/", StringComparison.Ordinal)
                    && !relative.Contains("/obj/", StringComparison.Ordinal);
            })
            // The call, not the name: comments may say it is gone.
            .Where(file => File.ReadAllText(file).Contains("MapIdentityApi<", StringComparison.Ordinal))
            .Select(file => Path.GetRelativePath(backend, file))
            .ToArray();

        Assert.True(callers.Length == 0, $"MapIdentityApi is called in: {string.Join(", ", callers)}");
    }

    /// <summary>
    /// The profile's password change: any signed-in account, its own password, on a budget of its own — it checks a
    /// password, so a stolen session could otherwise guess the account's at the global rate.
    /// </summary>
    [Fact]
    public async Task The_password_change_is_ours_signed_in_and_rate_limited()
    {
        var change = Assert.Single(
            await Routes.Value,
            endpoint =>
                endpoint.RoutePattern.RawText == "/api/Users/change-password"
                && endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.Contains(HttpMethods.Post)
        );

        Assert.NotEmpty(change.Metadata.GetOrderedMetadata<IAuthorizeData>());
        Assert.Null(change.Metadata.GetMetadata<IAllowAnonymous>());
        Assert.Equal(
            RateLimitPolicies.PasswordChange,
            change.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName
        );
        Assert.Equal("ChangePassword", change.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName);
    }

    /// <summary>An admin's reset of another account's password, on a per-user budget of its own.</summary>
    [Fact]
    public async Task The_admin_reset_is_rate_limited_per_admin()
    {
        var reset = Assert.Single(
            await Routes.Value,
            endpoint =>
                endpoint.RoutePattern.RawText == "/api/Users/{id}/reset-password"
                && endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.Contains(HttpMethods.Post)
        );

        Assert.Equal(RateLimitPolicies.PasswordReset, reset.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName);
    }
}
