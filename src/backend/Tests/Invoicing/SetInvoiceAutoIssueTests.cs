using System.Globalization;
using FluentValidation.TestHelper;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Invoicing.SetAutoIssue;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Tests.TestSupport;
using static KuyumSmart.Tests.Invoicing.InvoicingTestData;

namespace KuyumSmart.Tests.Invoicing;

/// <summary>
/// The owner switching the automatic run on. It invoices online orders, and whoever is not registered for e-Fatura —
/// nearly every buyer — is billed an e-Arşiv, so in a PayFlex mode it can be switched on only with an account that has an internet-sale prefix — the same rule the
/// screen's <c>CanIssueOnline</c> reads. Switched on without one, the run would halt on its first order, over an account
/// only the platform can change, and tell the owner again after every save.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class SetInvoiceAutoIssueTests(SqlServerFixture fixture)
{
    private static SetInvoiceAutoIssueCommandHandler Handler(ApplicationDbContext db, FakeCurrentUser owner) =>
        new(
            new InvoicingSettingsService(
                db,
                TestSecretProtector.Instance,
                Microsoft.Extensions.Options.Options.Create(new InvoicingOptions()),
                new FixedTimeProvider(Now)
            ),
            owner,
            new FixedTimeProvider(Now)
        );

    /// <summary>A tenant ready to invoice online in PayFlex's test environment, through <paramref name="account"/>.</summary>
    private async Task<FakeCurrentUser> TenantInPayFlexTestAsync(PayFlexAccount account)
    {
        var owner = FakeCurrentUser.ATenant();
        var settings = Settings();
        settings.SetPayFlexAccount(
            account,
            TestSecretProtector.Instance.Protect("s3cret", InvoicingSettings.SecretPurpose(owner.TenantId!.Value)),
            Now
        );
        Assert.True(settings.ChangeMode(InvoicingMode.PayFlexTest).IsSuccess);

        await using var db = fixture.CreateContext(owner);
        db.InvoicingSettings.Add(settings);
        await db.SaveChangesAsync();

        return owner;
    }

    [RequiresDockerFact]
    public async Task AnAccountWithNoInternetSalePrefix_CannotSwitchTheRunOn()
    {
        // A tenant that sells both ways, saved with the counter's prefix only.
        var owner = await TenantInPayFlexTestAsync(Account() with { OnlineEArchivePrefix = null });

        await using var db = fixture.CreateContext(owner);
        var result = await Handler(db, owner).Handle(new SetInvoiceAutoIssueCommand(true), CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal(InvoicingErrors.PayFlexOnlinePrefixMissing, result.Error);
    }

    [RequiresDockerFact]
    public async Task AnAccountWithTheInternetSalePrefix_SwitchesTheRunOn()
    {
        var owner = await TenantInPayFlexTestAsync(Account());

        await using var db = fixture.CreateContext(owner);
        var result = await Handler(db, owner).Handle(new SetInvoiceAutoIssueCommand(true), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.True(result.Value.AutoIssueEnabled);
    }

    /// <summary>A day chosen is the tenant's: its orders are invoiced from that day's midnight in Istanbul.</summary>
    [RequiresDockerFact]
    public async Task AChosenDay_StartsTheRunFromTheTenantsMidnight()
    {
        var owner = await TenantInPayFlexTestAsync(Account());

        await using var db = fixture.CreateContext(owner);
        var result = await Handler(db, owner)
            .Handle(new SetInvoiceAutoIssueCommand(true, new DateOnly(2026, 9, 28)), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(new DateTimeOffset(2026, 9, 27, 21, 0, 0, TimeSpan.Zero), result.Value.AutoIssueSince);
        // What the screen prints as the last look is the switch, not the chosen day.
        Assert.Equal(Now, result.Value.AutoIssueCheckedUntil);
    }
}

/// <summary>How far back the run may be started: today, or up to five of the tenant's days before it — never ahead.</summary>
public class SetInvoiceAutoIssueValidationTests
{
    // 2026-10-01 15:00 in Istanbul.
    private static TestValidationResult<SetInvoiceAutoIssueCommand> Validate(DateOnly? from) =>
        new SetInvoiceAutoIssueCommandValidator(new FakeLocalizer(), new FixedTimeProvider(Now)).TestValidate(
            new SetInvoiceAutoIssueCommand(true, from)
        );

    [Theory]
    [InlineData(null)]
    [InlineData("2026-10-01")]
    [InlineData("2026-09-26")]
    public void TodayOrUpToFiveDaysBack_IsTaken(string? day) =>
        Validate(day is null ? null : DateOnly.Parse(day, CultureInfo.InvariantCulture))
            .ShouldNotHaveValidationErrorFor(x => x.FromDay);

    [Theory]
    [InlineData("2026-10-02")]
    [InlineData("2026-09-25")]
    public void TomorrowOrSixDaysBack_IsRefused(string day) =>
        Validate(DateOnly.Parse(day, CultureInfo.InvariantCulture))
            .ShouldHaveValidationErrorFor(x => x.FromDay)
            .WithErrorMessage("Validation.Invoicing.AutoIssueFrom.OutOfReach");
}
