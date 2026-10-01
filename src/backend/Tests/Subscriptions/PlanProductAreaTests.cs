using FluentValidation.TestHelper;
using KuyumSmart.Application.SubscriptionPlans.Create;
using KuyumSmart.Application.SubscriptionPlans.Update;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Subscriptions;

/// <summary>
/// Core stopped being implied, so a plan can now be saved that opens no screen at all. Every plan must open the
/// counter (Core), the online orders (Marketplace), or both — the three plans the product sells.
/// </summary>
public class PlanProductAreaTests
{
    private static readonly CreateSubscriptionPlanCommandValidator Create = new(new FakeLocalizer());
    private static readonly UpdateSubscriptionPlanCommandValidator Update = new(new FakeLocalizer());

    [Theory]
    [InlineData(TenantModules.Core)]
    [InlineData(TenantModules.Marketplace)]
    [InlineData(TenantModules.Core | TenantModules.Marketplace)]
    public void APlanOpeningTheCounterOrTheOnlineOrders_IsAccepted(TenantModules modules)
    {
        Create.TestValidate(new CreateSubscriptionPlanCommand("Plan", modules, 10m, null)).ShouldNotHaveAnyValidationErrors();
        Update.TestValidate(new UpdateSubscriptionPlanCommand(1, "Plan", modules, 10m, null)).ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void APlanOpeningNeither_IsRefused()
    {
        const TenantModules modules = TenantModules.None;

        Create.TestValidate(new CreateSubscriptionPlanCommand("Plan", modules, 10m, null)).ShouldHaveValidationErrorFor(x => x.EnabledModules);
        Update.TestValidate(new UpdateSubscriptionPlanCommand(1, "Plan", modules, 10m, null)).ShouldHaveValidationErrorFor(x => x.EnabledModules);
    }
}
