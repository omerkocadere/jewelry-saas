using KuyumSmart.Api.Common;
using KuyumSmart.Api.Endpoints;
using KuyumSmart.Application.Common;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Interfaces.Subscriptions;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Tests.TestSupport;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Tests.Common;

/// <summary>
/// The endpoint-group gate: every group belongs to a module (the counter, Core, unless it says otherwise) and a
/// tenant whose plan lacks that module is refused on the wire — the menu's lock is only the honest half of it.
/// </summary>
public class ModuleGateEndpointFilterTests
{
    /// <param name="planModules">The plan's modules; null for a tenant with no plan on file.</param>
    private static async Task<object?> Call(
        TenantModules groupModule,
        TenantModules? planModules,
        int? tenantId = 1,
        bool isVip = false,
        params object[] endpointMetadata
    )
    {
        var services = new ServiceCollection()
            .AddSingleton<ICurrentUser>(new FakeCurrentUser { TenantId = tenantId })
            .AddSingleton<ISubscriptionStatusService>(
                new FixedSubscription(AccessLevel.Full, modules: planModules, isVip: isVip)
            )
            .BuildServiceProvider();
        var http = new DefaultHttpContext { RequestServices = services };
        http.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(endpointMetadata), "under test"));

        return await new ModuleGateEndpointFilter(groupModule).InvokeAsync(
            new DefaultEndpointFilterInvocationContext(http),
            _ => ValueTask.FromResult<object?>(Results.Ok())
        );
    }

    [Fact]
    public async Task AnIkasOnlyTenant_IsRefusedTheCounter_WithA403()
    {
        var result = await Call(TenantModules.Core, TenantModules.Marketplace);

        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ProblemHttpResult>(result).StatusCode);
    }

    [Fact]
    public async Task ATenantWithTheCounter_GoesThrough()
    {
        Assert.IsType<Ok>(await Call(TenantModules.Core, TenantModules.Core | TenantModules.Marketplace));
    }

    /// <summary>
    /// A group serving two modules — the ikas connection, which the online orders and the tracking panel share — opens to
    /// a plan with either of them, and to no other.
    /// </summary>
    [Theory]
    [InlineData(TenantModules.OrderTracking, true)]
    [InlineData(TenantModules.Marketplace, true)]
    [InlineData(TenantModules.Core, false)]
    public async Task AGroupOfTwoModules_OpensToAPlanWithEither(TenantModules plan, bool opens)
    {
        var result = await Call(TenantModules.Marketplace | TenantModules.OrderTracking, plan);

        if (opens)
            Assert.IsType<Ok>(result);
        else
            Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ProblemHttpResult>(result).StatusCode);
    }

    /// <summary>A tracking-panel-only tenant — a web shop with no counter — is refused the counter.</summary>
    [Fact]
    public async Task ATrackingOnlyTenant_IsRefusedTheCounter()
    {
        var result = await Call(TenantModules.Core, TenantModules.OrderTracking);

        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ProblemHttpResult>(result).StatusCode);
    }

    /// <summary>A platform admin, or an anonymous caller, has no plan to check — the endpoint's own policy decides.</summary>
    [Fact]
    public async Task ARequestWithNoTenant_IsNotTheGatesToRefuse()
    {
        Assert.IsType<Ok>(await Call(TenantModules.Core, TenantModules.None, tenantId: null));
    }

    /// <summary>
    /// An endpoint open to anyone — a product's public QR page — answers a stranger with no session, so it cannot refuse
    /// a signed-in one for the plan of a tenant that does not own what it shows. The owner of an online-only tenant scanning
    /// another jeweler's label would otherwise be refused what the same phone gets signed out.
    /// </summary>
    [Fact]
    public async Task AnEndpointOpenToAnyone_IsNotClosedByThePlan() =>
        Assert.IsType<Ok>(
            await Call(TenantModules.Core, TenantModules.Marketplace, endpointMetadata: new AllowAnonymousAttribute())
        );

    /// <summary>
    /// A tenant with no plan on file has no module, so the counter is shut — the same answer the middleware's
    /// payment-only level gives it, never a way around it.
    /// </summary>
    [Fact]
    public async Task ATenantWithNoPlan_IsRefusedTheCounter()
    {
        var result = await Call(TenantModules.Core, planModules: null);

        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ProblemHttpResult>(result).StatusCode);
    }

    /// <summary>
    /// VIP lifts what the subscription restricts — the access level, the payment banner (docs/SUBSCRIPTION-BILLING-SYSTEM.md,
    /// VIP bypass) — and nothing the plan does not include. A VIP tenant on the counter's plan has the counter and is
    /// refused the online orders, exactly as a tenant that pays.
    /// </summary>
    [Theory]
    [InlineData(TenantModules.Core, TenantModules.Core, true)]
    [InlineData(TenantModules.Core, TenantModules.Marketplace, false)]
    [InlineData(TenantModules.Marketplace, TenantModules.Marketplace, true)]
    [InlineData(TenantModules.Marketplace, TenantModules.Core, false)]
    public async Task AVipTenant_KeepsItsPlansModules_AndNoOther(
        TenantModules planModules,
        TenantModules groupModule,
        bool opens
    )
    {
        var result = await Call(groupModule, planModules, isVip: true);

        if (opens)
            Assert.IsType<Ok>(result);
        else
            Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ProblemHttpResult>(result).StatusCode);
    }

    /// <summary>
    /// The groups that belong to no product area, by name. Everything else is the counter's. A new group lands in
    /// Core without anyone deciding it — this list changes only when someone does.
    /// </summary>
    [Fact]
    public void OnlyTheAccountAndPlatformGroups_BelongToNoModule()
    {
        var groups = typeof(IEndpointGroup)
            .Assembly.GetExportedTypes()
            .Where(t => t is { IsAbstract: false, IsInterface: false } && t.IsAssignableTo(typeof(IEndpointGroup)))
            .ToDictionary(t => t.Name, EndpointGroupModules.Of);

        Assert.Equal(
            [
                "AiStudioStats",
                "CacheManagement",
                "Dashboard",
                "Impersonation",
                // How the tenant invoices — its counter's sales as much as its online orders, so no one module's.
                "Invoicing",
                "Notifications",
                // The platform's copy of MASAK's freeze list: no tenant, no plan.
                "PlatformFreezeList",
                "ShortCodes",
                "Stores",
                "SubscriptionPlans",
                "Subscriptions",
                "SystemHealth",
                // A platform admin sets another tenant's PayFlex account and mode: no tenant, no plan.
                "TenantInvoicing",
                "Tenants",
                "Users",
            ],
            groups.Where(g => g.Value == TenantModules.None).Select(g => g.Key).Order(StringComparer.Ordinal)
        );
        // The online orders, and what invoicing has that only they use: the automatic run and its leftovers.
        Assert.Equal(
            ["MarketplaceIkas", "MarketplaceInvoicing"],
            groups.Where(g => g.Value == TenantModules.Marketplace).Select(g => g.Key).Order(StringComparer.Ordinal)
        );
        // The tracking panel and its report, and the ikas connection it shares with the online orders — open to a plan
        // with either.
        Assert.Equal(
            ["OrderTracking", "OrderTrackingReports"],
            groups.Where(g => g.Value == TenantModules.OrderTracking).Select(g => g.Key).Order(StringComparer.Ordinal)
        );
        Assert.Equal(
            ["IkasConnection"],
            groups
                .Where(g => g.Value == (TenantModules.Marketplace | TenantModules.OrderTracking))
                .Select(g => g.Key)
                .Order(StringComparer.Ordinal)
        );
        Assert.All(
            groups.Where(g =>
                g.Value
                    is not (
                        TenantModules.None
                        or TenantModules.Marketplace
                        or TenantModules.OrderTracking
                        or (TenantModules.Marketplace | TenantModules.OrderTracking)
                    )
            ),
            g => Assert.Equal(TenantModules.Core, g.Value)
        );
    }

    /// <summary>Every module answers with its own "not in your plan" — a new one without an entry throws at the gate.</summary>
    [Fact]
    public void EveryModule_HasItsOwnRefusal()
    {
        foreach (var module in Enum.GetValues<TenantModules>().Where(m => m != TenantModules.None))
            Assert.Equal(ErrorType.Forbidden, ModuleAccess.NotEnabled(module).Type);
    }
}
