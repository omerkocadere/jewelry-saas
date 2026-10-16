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

    /// <summary>A shop ready to invoice online in PayFlex's test environment, through <paramref name="account"/>.</summary>
    private async Task<FakeCurrentUser> ShopInPayFlexTestAsync(PayFlexAccount account)
    {
        var owner = FakeCurrentUser.AShop();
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
        // A shop that sells both ways, saved with the counter's prefix only.
        var owner = await ShopInPayFlexTestAsync(Account() with { OnlineEArchivePrefix = null });

        await using var db = fixture.CreateContext(owner);
        var result = await Handler(db, owner).Handle(new SetInvoiceAutoIssueCommand(true), CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal(InvoicingErrors.PayFlexOnlinePrefixMissing, result.Error);
    }

    [RequiresDockerFact]
    public async Task AnAccountWithTheInternetSalePrefix_SwitchesTheRunOn()
    {
        var owner = await ShopInPayFlexTestAsync(Account());

        await using var db = fixture.CreateContext(owner);
        var result = await Handler(db, owner).Handle(new SetInvoiceAutoIssueCommand(true), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.True(result.Value.AutoIssueEnabled);
    }
}
