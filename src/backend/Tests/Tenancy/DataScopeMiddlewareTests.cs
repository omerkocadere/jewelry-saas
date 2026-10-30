using System.Security.Claims;
using KuyumSmart.Api.Middleware;
using KuyumSmart.Application.Common.Interfaces.Subscriptions;
using KuyumSmart.Application.Common.Interfaces.Tenancy;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Infrastructure.Authentication;
using KuyumSmart.Infrastructure.Tenancy;
using KuyumSmart.Tests.TestSupport;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace KuyumSmart.Tests.Tenancy;

/// <summary>
/// A request's data scope comes from the principal authentication produced: the tenant its tenant claim names, the
/// platform for a SuperAdmin with none, nothing for anyone else.
/// </summary>
public class DataScopeMiddlewareTests
{
    [Fact]
    public async Task A_tenant_user_gets_their_tenant() =>
        Assert.Equal(
            DataScope.Tenant(5),
            await ScopeOfAsync(SignedIn(Roles.TenantAdmin, new Claim(ClaimsPrincipalExtensions.TenantIdClaimType, "5")))
        );

    /// <summary>The claims are the target's: the tenant, the target's role, and only a note of who is acting.</summary>
    [Fact]
    public async Task An_impersonated_session_gets_the_target_tenant() =>
        Assert.Equal(
            DataScope.Tenant(9),
            await ScopeOfAsync(
                SignedIn(
                    Roles.StoreStaff,
                    new Claim(ClaimsPrincipalExtensions.TenantIdClaimType, "9"),
                    new Claim(ClaimsPrincipalExtensions.ImpersonatorIdClaimType, "1")
                )
            )
        );

    [Fact]
    public async Task A_SuperAdmin_without_a_tenant_gets_platform() =>
        Assert.Equal(DataScope.Platform, await ScopeOfAsync(SignedIn(Roles.SuperAdmin)));

    [Fact]
    public async Task An_anonymous_request_gets_none()
    {
        Assert.Equal(DataScope.None, await ScopeOfAsync(new ClaimsPrincipal(new ClaimsIdentity())));

        // A claim on an identity nobody authenticated names no tenant.
        var unauthenticated = new ClaimsPrincipal(
            new ClaimsIdentity([new Claim(ClaimsPrincipalExtensions.TenantIdClaimType, "5")])
        );
        Assert.Equal(DataScope.None, await ScopeOfAsync(unauthenticated));

        // Nor does a signed-in principal that is neither a tenant's nor the platform's.
        Assert.Equal(DataScope.None, await ScopeOfAsync(SignedIn(Roles.TenantAdmin)));
    }

    /// <summary>
    /// The subscription gate reads the database for the tenant before any endpoint runs; by then the request's scope
    /// is the tenant's.
    /// </summary>
    /// <remarks>
    /// The two middlewares on one request, in the order <c>Program.cs</c> puts them. The test project has no HTTP
    /// host, so this composes them by hand rather than through one.
    /// </remarks>
    [Fact]
    public async Task Pipeline_sets_the_scope_before_any_reader()
    {
        await using var services = new ServiceCollection().AddDataScope().BuildServiceProvider(validateScopes: true);
        await using var request = services.CreateAsyncScope();
        var http = Request(
            request.ServiceProvider,
            SignedIn(Roles.TenantAdmin, new Claim(ClaimsPrincipalExtensions.TenantIdClaimType, "7"))
        );
        http.Request.Method = HttpMethods.Get;
        http.Request.Path = "/api/products";
        http.Response.Body = new MemoryStream();

        var reader = new ScopeReadingStatus(request.ServiceProvider.GetRequiredService<IDataScope>());
        var gate = new SubscriptionStatusMiddleware(
            _ => Task.CompletedTask,
            NullLogger<SubscriptionStatusMiddleware>.Instance
        );
        var pipeline = new DataScopeMiddleware(context =>
            gate.InvokeAsync(context, reader, FakeCurrentUser.OnTenant(7), new FakeLocalizer())
        );

        await pipeline.InvokeAsync(http, request.ServiceProvider.GetRequiredService<DataScopeHolder>());

        Assert.Equal(DataScope.Tenant(7), reader.Seen);
    }

    private static async Task<DataScope> ScopeOfAsync(ClaimsPrincipal user)
    {
        await using var services = new ServiceCollection().AddDataScope().BuildServiceProvider(validateScopes: true);
        await using var request = services.CreateAsyncScope();

        DataScope? seen = null;
        var middleware = new DataScopeMiddleware(context =>
        {
            seen = context.RequestServices.GetRequiredService<IDataScope>().Current;
            return Task.CompletedTask;
        });
        await middleware.InvokeAsync(
            Request(request.ServiceProvider, user),
            request.ServiceProvider.GetRequiredService<DataScopeHolder>()
        );

        return seen ?? throw new InvalidOperationException("The middleware never called the rest of the pipeline.");
    }

    private static DefaultHttpContext Request(IServiceProvider services, ClaimsPrincipal user) =>
        new() { RequestServices = services, User = user };

    private static ClaimsPrincipal SignedIn(string role, params Claim[] claims) =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.Role, role), .. claims], "Identity.Application"));

    /// <summary>The subscription status the gate reads, noting which scope the read ran in.</summary>
    private sealed class ScopeReadingStatus(IDataScope scope) : ISubscriptionStatusService
    {
        private readonly FixedSubscription _status = new(AccessLevel.Full);

        public DataScope? Seen { get; private set; }

        public Task<SubscriptionStatusDto> GetStatusAsync(int tenantId, CancellationToken ct = default)
        {
            Seen = scope.Current;
            return _status.GetStatusAsync(tenantId, ct);
        }

        public Task InvalidateCacheAsync(int tenantId, CancellationToken ct = default) => Task.CompletedTask;
    }
}
