using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Domain.Subscriptions;
using Mapster;
using static KuyumSmart.Tests.Subscriptions.SubscriptionTestFactory;

namespace KuyumSmart.Tests.Subscriptions;

/// <summary>
/// A set of modules is a list of names wherever it leaves the server — never the <c>[Flags]</c> value written whole,
/// "Core, Marketplace", which the client would have to split and the OpenAPI document cannot describe.
/// </summary>
public class PlanModulesOnTheWireTests
{
    private static readonly SubscriptionPlan Both = Plan(TenantModules.Core | TenantModules.Marketplace);

    [Fact]
    public void ASubscriptionsPlan_CarriesItsModulesAsNames() =>
        Assert.Equal(
            [TenantModules.Core, TenantModules.Marketplace],
            PlanInfoDto.Of(Subscription.Create(1, Both, BillingCycle.Monthly, Start, 1)).EnabledModules
        );

    [Fact]
    public void APeriodsSnapshot_CarriesItsModulesAsNames()
    {
        var config = new TypeAdapterConfig();
        config.Scan(typeof(PlanInfoDto).Assembly);
        PaidMonthly(out var period, plan: Both);

        Assert.Equal(
            [TenantModules.Core, TenantModules.Marketplace],
            period.Adapt<SubscriptionPeriodDto>(config).EnabledModulesSnapshot
        );
    }
}
