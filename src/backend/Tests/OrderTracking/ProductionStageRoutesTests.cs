using System.Security.Claims;
using KuyumSmart.Api.Extensions;
using KuyumSmart.Application;
using KuyumSmart.Domain.Common;
using KuyumSmart.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// Who reaches the production stages: every tenant role adds one by its name, from the stage pickers; renaming,
/// recolouring, deleting and counting the pieces that stand on a stage stay the owner's.
/// </summary>
/// <remarks>
/// The route table is the one startup builds (<see cref="WebApplicationExtensions.MapEndpoints"/> over the services
/// <c>Program</c> registers), as <c>DhlRoutesTests</c> reads it; the host is never started and no database is opened.
/// </remarks>
public class ProductionStageRoutesTests
{
    private const string Add = "/api/order-tracking/stages/add";
    private const string Save = "/api/order-tracking/stages";
    private const string Delete = "/api/order-tracking/stages/delete";
    private const string Pieces = "/api/order-tracking/stages/pieces";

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

    private static async Task<RouteEndpoint> EndpointAsync(string method, string route)
    {
        var endpoint = Assert.Single(
            await Routes.Value,
            e =>
                e.RoutePattern.RawText?.TrimEnd('/') == route
                && e.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.Contains(method)
        );
        Assert.Null(endpoint.Metadata.GetMetadata<IAllowAnonymous>());
        return endpoint;
    }

    private static async Task<string[]> PoliciesOfAsync(string method, string route) =>
        [
            .. (await EndpointAsync(method, route))
                .Metadata.GetOrderedMetadata<IAuthorizeData>()
                .Select(a => a.Policy)
                .OfType<string>(),
        ];

    /// <summary>Whether a caller holding only this role passes what the endpoint asks, as the authorization middleware decides it.</summary>
    private static async Task<bool> RoleReachesAsync(string role, string method, string route)
    {
        var endpoint = await EndpointAsync(method, route);
        await using var app = App();
        using var scope = app.Services.CreateScope();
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

    [Fact]
    public async Task AddingAStage_IsEveryTenantRoles()
    {
        // Fails if: the add route moves to the owner group (the pickers could no longer add for a staff role).
        Assert.Equal([SecurityExtensions.AnyTenantRolePolicy], await PoliciesOfAsync(HttpMethods.Post, Add));
    }

    [Theory]
    [InlineData("POST", Save)]
    [InlineData("POST", Delete)]
    [InlineData("POST", Pieces)]
    public async Task ChangingAndDeletingStages_IsTheOwners(string method, string route)
    {
        // Fails if: the save, the delete or the count moves to the staff group.
        Assert.Equal([SecurityExtensions.TenantAdminPolicy], await PoliciesOfAsync(method, route));
    }

    [Theory]
    [InlineData(Roles.StoreStaff)]
    [InlineData(Roles.StockOfficer)]
    public async Task AStaffRole_AddsAStage_ButNeitherRenamesNorDeletesOne(string role)
    {
        // Fails if: the add route moves to the owner group, or save/delete/count move to the staff group.
        Assert.True(await RoleReachesAsync(role, HttpMethods.Post, Add));
        Assert.False(await RoleReachesAsync(role, HttpMethods.Post, Save));
        Assert.False(await RoleReachesAsync(role, HttpMethods.Post, Delete));
        Assert.False(await RoleReachesAsync(role, HttpMethods.Post, Pieces));
    }

    [Fact]
    public async Task TheOwner_ReachesEveryStageRoute()
    {
        // Fails if: a stage route is gated on something the owner's role does not hold.
        foreach (var route in new[] { Add, Save, Delete, Pieces })
            Assert.True(await RoleReachesAsync(Roles.TenantAdmin, HttpMethods.Post, route));
    }
}
