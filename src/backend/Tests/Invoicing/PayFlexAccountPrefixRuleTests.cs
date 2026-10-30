using FluentValidation.TestHelper;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.TenantInvoicing.Common;
using KuyumSmart.Application.TenantInvoicing.SavePayFlexAccount;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Tests.TestSupport;
using static KuyumSmart.Tests.Invoicing.InvoicingTestData;

namespace KuyumSmart.Tests.Invoicing;

/// <summary>
/// Which e-Arşiv prefix a tenant's PayFlex account cannot be saved without — its plan's to say, and the server's to
/// hold it to — and that each kind of invoice has its own sender unit, never blank.
/// </summary>
/// <remarks>
/// <para>The rule this pins lived in the platform's form alone: a box for each way the tenant sells, and a one-way
/// tenant's box marked required. The endpoint took any account with one e-Arşiv prefix, so the same request sent past
/// the form saved a counter-only tenant an account that could number none of its fişler.</para>
/// <para>No database: the validator asks one thing, which ways the tenant sells, and that is the subscription's answer.</para>
/// </remarks>
public class PayFlexAccountPrefixRuleTests
{
    private const string Counter = nameof(SaveTenantPayFlexAccountCommand.CounterEArchivePrefix);
    private const string Online = nameof(SaveTenantPayFlexAccountCommand.OnlineEArchivePrefix);

    /// <summary>The validator for a tenant on a plan with <paramref name="modules"/> — or, with none, on a plan that names no way of selling.</summary>
    private static SaveTenantPayFlexAccountCommandValidator ValidatorFor(TenantModules? modules)
    {
        // Never opened: which ways a tenant sells is read from its subscription, not from a table.
        var db = ModelOnlyContext.Create();
        var settings = new InvoicingSettingsService(
            db,
            TestSecretProtector.Instance,
            Microsoft.Extensions.Options.Options.Create(new InvoicingOptions()),
            new FixedTimeProvider(Now)
        );

        return new(
            new FakeLocalizer(),
            new TenantInvoicingService(db, settings, new FixedSubscription(AccessLevel.Full, modules: modules))
        );
    }

    /// <summary>The account as the admin would save it, with these two e-Arşiv prefixes.</summary>
    private static SaveTenantPayFlexAccountCommand Saved(string? counter, string? online) =>
        new(
            TenantId: 7,
            PayFlexEnvironment.Test,
            1000,
            "DevTest",
            "s3cret",
            online,
            counter,
            "KGF",
            "defaultgb",
            "defaultea"
        );

    [Fact]
    public async Task ATenantThatSellsOnlyOverTheCounter_MustGiveTheCountersPrefix()
    {
        var validator = ValidatorFor(TenantModules.Core);

        // An internet-sale prefix alone numbers nothing this tenant sells.
        var withoutIt = await validator.TestValidateAsync(Saved(counter: null, online: "ARI"));
        withoutIt.ShouldHaveValidationErrorFor(Counter).WithErrorMessage("Validation.Invoicing.Prefix.CounterRequired");

        // Said once, as what it is — not also as "one of the two".
        var withNeither = await validator.TestValidateAsync(Saved(counter: " ", online: null));
        Assert.Equal(
            ["Validation.Invoicing.Prefix.CounterRequired"],
            withNeither.Errors.Where(e => e.PropertyName is Counter or Online).Select(e => e.ErrorMessage)
        );

        (await validator.TestValidateAsync(Saved(counter: "KGA", online: null))).ShouldNotHaveAnyValidationErrors();
        // The other one besides it is the admin's to give or not.
        (await validator.TestValidateAsync(Saved(counter: "KGA", online: "ARI"))).ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public async Task ATenantThatSellsOnlyOnline_MustGiveTheInternetSalePrefix()
    {
        var validator = ValidatorFor(TenantModules.Marketplace);

        var withoutIt = await validator.TestValidateAsync(Saved(counter: "KGA", online: null));
        withoutIt.ShouldHaveValidationErrorFor(Online).WithErrorMessage("Validation.Invoicing.Prefix.OnlineRequired");
        withoutIt.ShouldNotHaveValidationErrorFor(Counter);

        (await validator.TestValidateAsync(Saved(counter: null, online: "ARI"))).ShouldNotHaveAnyValidationErrors();
    }

    [Theory]
    [InlineData(TenantModules.Core | TenantModules.Marketplace)]
    [InlineData(null)]
    public async Task ATenantThatSellsBothWays_OrOnAPlanThatNamesNeither_MayLeaveEitherOut_ButNotBoth(
        TenantModules? modules
    )
    {
        var validator = ValidatorFor(modules);

        // It may invoice only one way through PayFlex — which is the admin's call.
        (await validator.TestValidateAsync(Saved(counter: "KGA", online: null))).ShouldNotHaveAnyValidationErrors();
        (await validator.TestValidateAsync(Saved(counter: null, online: "ARI"))).ShouldNotHaveAnyValidationErrors();

        // With neither it could invoice nobody but a registered company.
        var withNeither = await validator.TestValidateAsync(Saved(counter: null, online: ""));
        withNeither
            .ShouldHaveValidationErrorFor(Counter)
            .WithErrorMessage("Validation.Invoicing.Prefix.OneEArchiveRequired");
        withNeither.ShouldNotHaveValidationErrorFor(Online);
    }

    [Fact]
    public async Task APrefixThatIsNotThreeLettersOrDigits_IsStillRefusedAsOne()
    {
        // The plan's rule is about which prefix is there, not what one looks like: that stays its own refusal.
        var misspelt = await ValidatorFor(TenantModules.Core).TestValidateAsync(Saved(counter: "KG", online: null));

        misspelt.ShouldHaveValidationErrorFor(Counter).WithErrorMessage("Validation.Invoicing.Prefix.Invalid");
    }

    [Theory]
    [InlineData("", "defaultea", nameof(SaveTenantPayFlexAccountCommand.EInvoiceSenderAlias))]
    [InlineData("defaultgb", " ", nameof(SaveTenantPayFlexAccountCommand.EArchiveSenderAlias))]
    public async Task EachKindOfInvoice_NeedsItsOwnSenderUnit_NeverBlank(
        string eInvoice,
        string eArchive,
        string refused
    )
    {
        var command = Saved(counter: "KGA", online: "ARI") with
        {
            EInvoiceSenderAlias = eInvoice,
            EArchiveSenderAlias = eArchive,
        };

        var result = await ValidatorFor(TenantModules.Core | TenantModules.Marketplace).TestValidateAsync(command);

        // The rest of the command is valid, so the blank unit is the one thing refused.
        Assert.Equal(refused, Assert.Single(result.Errors).PropertyName);
    }
}
