using System.Text.Json;
using KuyumSmart.Application.Common.Interfaces.Invoicing;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.CurrentAccounts.Common;
using KuyumSmart.Application.CurrentAccounts.GetEntries;
using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Sales.GetSaleById;
using KuyumSmart.Application.Sales.GetSales;
using KuyumSmart.Application.Sales.Invoicing.Common;
using KuyumSmart.Application.Sales.Invoicing.GetSaleInvoice;
using KuyumSmart.Application.Sales.Invoicing.GetSaleInvoiceFile;
using KuyumSmart.Application.Sales.Invoicing.IssueSaleInvoice;
using KuyumSmart.Application.Sales.Invoicing.PreviewSaleInvoice;
using KuyumSmart.Application.Sales.Invoicing.RefreshSaleInvoice;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Identity;
using KuyumSmart.Infrastructure.Services.Invoicing;
using KuyumSmart.Infrastructure.Services.Security;
using KuyumSmart.Tests.Invoicing;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using static KuyumSmart.Tests.Invoicing.InvoicingTestData;
using AppRoles = KuyumSmart.Domain.Common.Roles;

namespace KuyumSmart.Tests.Sales.Invoicing;

/// <summary>
/// A fiş's invoice against a real database, through the handlers the counter's screens call: the preview a manager is
/// shown, the invoice they issue with the share and the rate they chose, the claim that stops a second one, the drawer
/// that decides who may issue at all, and what every screen that shows a sale is told about its invoice.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class SaleInvoiceRequestTests(SqlServerFixture fixture) : IAsyncLifetime
{
    private static readonly AesGcmSecretProtector Protector = TestSecretProtector.Instance;

    /// <summary>The fişler this test rang up, taken back out with their invoices when it ends.</summary>
    private readonly List<int> _fisler = [];

    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync() => FisSeed.RemoveAsync(fixture, _fisler);

    /// <summary>A tenant of its own: a store with two drawers, a customer with a card, and invoicing set up in a mode.</summary>
    private sealed record Seeded(
        FakeCurrentUser Owner,
        int StoreId,
        int DrawerId,
        int OtherDrawerId,
        int CounterpartyId
    );

    /// <summary>A sales channel that must never hear of a fiş's invoice: it was sold at the counter.</summary>
    private sealed class NoChannel : IChannelInvoiceRecorder
    {
        public Task<Result> RecordAsync(
            InvoicingSettings settings,
            Invoice invoice,
            PayFlexCredentials credentials,
            CancellationToken cancellationToken
        ) => throw new InvalidOperationException("A fiş's invoice is recorded in no sales channel.");
    }

    private async Task<Seeded> TenantAsync(
        InvoicingMode mode = InvoicingMode.Simulation,
        Action<InvoicingSettings>? also = null,
        Action<Counterparty>? counterparty = null
    )
    {
        int tenantId;
        await using (var db = fixture.CreateContext())
        {
            var tenant = new Tenant { Name = $"Tenant {Guid.NewGuid():N}"[..20] };
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();
            tenantId = tenant.Id;
        }

        var owner = FakeCurrentUser.OnTenant(tenantId);
        await using var own = fixture.CreateContext(owner);

        var store = new Store { TenantId = tenantId, Name = "Merkez" };
        own.Stores.Add(store);
        await own.SaveChangesAsync();

        var drawer = Vault.OpenDrawer("Tezgah", store.Id);
        var otherDrawer = Vault.OpenDrawer("Vitrin", store.Id);
        drawer.TenantId = otherDrawer.TenantId = tenantId;
        own.Vaults.AddRange(drawer, otherDrawer);

        var card = new Counterparty
        {
            TenantId = tenantId,
            FullName = "Mehmet Demir",
            Type = CounterpartyType.Individual,
            NationalId = "12345678901",
            Address = "Bağdat Cad. 10",
            City = "İstanbul",
        };
        counterparty?.Invoke(card);
        own.Counterparties.Add(card);

        var settings = Settings();
        if (InvoicingSettings.EnvironmentOf(mode) is { } environment)
        {
            settings.SetPayFlexAccount(
                Account(environment),
                Protector.Protect("secret", InvoicingSettings.SecretPurpose(tenantId)),
                Now
            );
            Assert.True(settings.ChangeMode(mode).IsSuccess);
        }

        also?.Invoke(settings);
        own.InvoicingSettings.Add(settings);
        await own.SaveChangesAsync();

        return new Seeded(owner, store.Id, drawer.Id, otherDrawer.Id, card.Id);
    }

    /// <summary>Ten grams of 24 ayar bar out of the drawer at 1.000 TL a gram, paid in cash: a 10.000 TL gold sale.</summary>
    private static SaleDocumentItem[] ABar() =>
        [
            SaleDocumentItem.ForValuable(
                ValuableRef.Gold(Karat.Karat24),
                LinePricing.Of(PriceBasis.PerUnit, 10m, 1_000m),
                pureGoldGrams: 10m,
                fineValue: 10m
            ),
        ];

    /// <summary>Rings a fiş up in the tenant — a plain 10.000 TL gold sale to its customer unless told otherwise.</summary>
    private async Task<int> SoldAsync(
        Seeded tenant,
        string no = "2026-00001",
        bool withCounterparty = true,
        SaleDocumentItem[]? items = null,
        SaleDocumentTender[]? tenders = null,
        int? drawerId = null
    )
    {
        items ??= ABar();
        var fis = SaleDocument.Complete(
            no,
            tenant.StoreId,
            drawerId ?? tenant.DrawerId,
            withCounterparty ? tenant.CounterpartyId : null,
            DisplayCurrency.TRY,
            SaleKind.Gold,
            items,
            tenders ?? [FisLines.Taken(items.Sum(i => i.LineTotal))],
            LedgerResidual.InMoney(SettlementUnit.TRY, 0m),
            new SaleSeal(1_000m, PureGoldRateSource.Feed, null, 0m),
            new SaleDocumentContext(Now, null, "Ayşe"),
            IdentificationStamps.Small
        );
        fis.TenantId = tenant.Owner.TenantId!.Value;

        await using var db = fixture.CreateContext(tenant.Owner);
        db.SaleDocuments.Add(fis);
        await db.SaveChangesAsync();
        _fisler.Add(fis.Id);
        return fis.Id;
    }

    private static Microsoft.Extensions.Options.IOptions<InvoicingOptions> Server(bool allowLive) =>
        Microsoft.Extensions.Options.Options.Create(new InvoicingOptions { AllowLive = allowLive });

    /// <summary>The tenant's settings as the app wires them: read, checked against the server's switch, their password opened.</summary>
    private static InvoicingSettingsService SettingsOf(ApplicationDbContext db, bool allowLive = false) =>
        new(db, Protector, Server(allowLive), new FixedTimeProvider(Now));

    private static SaleInvoiceReader Reader(ApplicationDbContext db, FakeCurrentUser user) =>
        new(db, user, SettingsOf(db), SeededGoldCoinCatalog.Over(db));

    private static InvoiceIssuer Issuer(
        ApplicationDbContext db,
        IPayFlexClient? payFlex = null,
        bool allowLive = false
    ) =>
        new(
            db,
            SettingsOf(db, allowLive),
            payFlex ?? new FakePayFlex(),
            new RecordingRenderer(),
            new NoChannel(),
            new SqlInvoiceLock(db),
            Server(allowLive),
            new FixedTimeProvider(Now),
            NullLogger<InvoiceIssuer>.Instance
        );

    /// <summary>The invoice the "Fatura kes" button issued — what most tests here are about.</summary>
    private async Task<Result<InvoiceStateDto>> IssueAsync(
        Seeded tenant,
        int fisId,
        FakeCurrentUser? asUser = null,
        IPayFlexClient? payFlex = null,
        decimal? share = null,
        decimal? vat = null,
        InvoicingMode? confirmed = null,
        bool allowLive = false
    ) =>
        (await IssuedAsync(tenant, fisId, asUser, payFlex, share, vat, confirmed, allowLive)).Map(answer =>
            answer.Invoice
        );

    /// <summary>All the button is answered with: the invoice, and the badge the fiş's lists now read for it.</summary>
    private async Task<Result<SaleInvoiceDto>> IssuedAsync(
        Seeded tenant,
        int fisId,
        FakeCurrentUser? asUser = null,
        IPayFlexClient? payFlex = null,
        decimal? share = null,
        decimal? vat = null,
        InvoicingMode? confirmed = null,
        bool allowLive = false,
        FakeScreening? screening = null
    )
    {
        var user = asUser ?? tenant.Owner;
        await using var db = fixture.CreateContext(user);
        var mode = confirmed ?? (await db.InvoicingSettings.AsNoTracking().SingleAsync()).Mode;
        return await new IssueSaleInvoiceCommandHandler(
            Issuer(db, payFlex, allowLive),
            SettingsOf(db, allowLive),
            Reader(db, user),
            new SaleInvoiceBadges(db, user),
            user,
            screening ?? FakeScreening.Passing()
        ).Handle(new IssueSaleInvoiceCommand(fisId, mode, share, vat), CancellationToken.None);
    }

    /// <summary>The fiş's invoice as its dialog reads it, with the badge beside it.</summary>
    private static Task<Result<SaleInvoiceDto>> ShownAsync(ApplicationDbContext db, FakeCurrentUser user, int fisId) =>
        new GetSaleInvoiceQueryHandler(Reader(db, user), new SaleInvoiceBadges(db, user)).Handle(
            new GetSaleInvoiceQuery(fisId),
            CancellationToken.None
        );

    /// <summary>PayFlex asked what became of the fiş's invoice, by whoever is looking at it.</summary>
    private static Task<Result<SaleInvoiceDto>> RefreshedAsync(
        ApplicationDbContext db,
        FakeCurrentUser user,
        int fisId,
        IPayFlexClient? payFlex = null
    ) =>
        new RefreshSaleInvoiceCommandHandler(
            Issuer(db, payFlex),
            Reader(db, user),
            new SaleInvoiceBadges(db, user),
            user
        ).Handle(new RefreshSaleInvoiceCommand(fisId), CancellationToken.None);

    private async Task<Result<SaleInvoicePreviewDto>> PreviewAsync(
        Seeded tenant,
        int fisId,
        FakeCurrentUser? asUser = null,
        decimal? share = null,
        decimal? vat = null
    )
    {
        var user = asUser ?? tenant.Owner;
        await using var db = fixture.CreateContext(user);
        return await new PreviewSaleInvoiceQueryHandler(Issuer(db), SettingsOf(db), Reader(db, user), user).Handle(
            new PreviewSaleInvoiceQuery(fisId, share, vat),
            CancellationToken.None
        );
    }

    private async Task<Invoice> TheInvoiceAsync(Seeded tenant)
    {
        await using var db = fixture.CreateContext(tenant.Owner);
        return await db.Invoices.AsNoTracking().SingleAsync();
    }

    [RequiresDockerFact]
    public async Task AnInvoiceForAHeldCustomer_GetsApprovalRequired_AndNothingIsSent()
    {
        var tenant = await TenantAsync();
        var fis = await SoldAsync(tenant);
        var payFlex = new FakePayFlex();
        var screening = FakeScreening.Holding();

        var issued = await IssuedAsync(tenant, fis, payFlex: payFlex, screening: screening);

        Assert.Equal(ComplianceErrors.ApprovalRequired, issued.Error);
        Assert.Equal([(tenant.CounterpartyId, ScreeningTrigger.InvoiceIssue)], screening.Calls);
        Assert.Empty(payFlex.Sent);
        await using var db = fixture.CreateContext(tenant.Owner);
        Assert.False(await db.Invoices.AnyAsync());
    }

    [RequiresDockerFact]
    public async Task TheDemo_InvoicesAFis_AndASecondTapIsRefused()
    {
        var tenant = await TenantAsync();
        var fisId = await SoldAsync(tenant);

        var issued = (await IssueAsync(tenant, fisId)).Value;

        Assert.Equal(
            (InvoiceStatus.Issued, InvoicingMode.Simulation, InvoiceKind.EArchive),
            (issued.Status, issued.Mode, issued.Kind)
        );
        Assert.StartsWith("DEMO-2026-", issued.InvoiceNumber);
        Assert.Equal(
            (TaxScheme.GoldSpecialBase, 10_000m, 20m, 20m, 333.33m),
            (
                issued.Figures.Scheme,
                issued.Figures.Total,
                issued.Figures.LaborSharePercent,
                issued.Figures.VatPercent,
                issued.Figures.Vat
            )
        );
        Assert.Equal(InvoicingErrors.AlreadyInvoiced, (await IssueAsync(tenant, fisId)).Error);

        var row = await TheInvoiceAsync(tenant);
        Assert.Equal((fisId, "2026-00001", InvoiceOrigin.Manual), (row.SaleDocumentId, row.SourceNumber, row.Origin));
        Assert.Equal("Külçe Altın 24 Ayar (gr)", Assert.Single(row.Items).Name);
    }

    [RequiresDockerFact]
    public async Task TheShareAndTheRateTheIssuerChose_AreWhatIsIssued()
    {
        var tenant = await TenantAsync();
        var fisId = await SoldAsync(tenant);

        var issued = (await IssueAsync(tenant, fisId, share: 35m, vat: 10m)).Value;

        Assert.Equal(
            (35m, 10m, 318.18m),
            (issued.Figures.LaborSharePercent, issued.Figures.VatPercent, issued.Figures.Vat)
        );
        var row = await TheInvoiceAsync(tenant);
        Assert.Equal((35m, 10m, 3_181.82m), (row.LaborSharePercent, row.VatPercent, row.SpecialBase));
    }

    [RequiresDockerFact]
    public async Task TwoTapsAtOnce_LeaveOneInvoice()
    {
        var tenant = await TenantAsync();
        var fisId = await SoldAsync(tenant);

        var taps = await Task.WhenAll(IssueAsync(tenant, fisId), IssueAsync(tenant, fisId), IssueAsync(tenant, fisId));

        Assert.Single(taps, tap => tap.IsSuccess);
        Assert.All(
            taps.Where(tap => tap.IsFailure),
            tap => Assert.Contains(tap.Error, new[] { InvoicingErrors.AlreadyInvoiced, InvoicingErrors.InProgress })
        );
        await using var db = fixture.CreateContext(tenant.Owner);
        Assert.Equal(1, await db.Invoices.CountAsync());
    }

    [RequiresDockerFact]
    public async Task TwoTapsAtOnce_OnARefusedInvoice_SendOneNewAttempt()
    {
        var tenant = await TenantAsync(InvoicingMode.PayFlexTest);
        var fisId = await SoldAsync(tenant);
        var refusing = new FakePayFlex
        {
            SendAnswer = new PayFlexAnswer(PayFlexOutcome.Refused, Code: "1200", Reason: "Alıcı hatalı"),
        };
        Assert.True((await IssueAsync(tenant, fisId, payFlex: refusing)).IsFailure);

        // The row is there already, so no unique index stands between the taps: its row version does.
        var payFlex = new FakePayFlex();
        var taps = await Task.WhenAll(
            IssueAsync(tenant, fisId, payFlex: payFlex),
            IssueAsync(tenant, fisId, payFlex: payFlex),
            IssueAsync(tenant, fisId, payFlex: payFlex)
        );

        Assert.Single(taps, tap => tap.IsSuccess);
        Assert.All(
            taps.Where(tap => tap.IsFailure),
            tap => Assert.Contains(tap.Error, new[] { InvoicingErrors.AlreadyInvoiced, InvoicingErrors.InProgress })
        );
        Assert.Single(payFlex.Sent);
        var row = await TheInvoiceAsync(tenant);
        Assert.Equal((2, InvoiceStatus.Sent), (row.Attempt, row.Status));
    }

    [RequiresDockerFact]
    public async Task ThePreview_ShowsTheFiguresTheBuyerAndTheDefaults_AndNobodysIdentity()
    {
        var tenant = await TenantAsync();
        var fisId = await SoldAsync(tenant);

        var preview = (await PreviewAsync(tenant, fisId)).Value;

        Assert.Equal((InvoicingMode.Simulation, TaxScheme.GoldSpecialBase), (preview.Mode, preview.Scheme));
        Assert.Equal(
            ("Mehmet Demir", false, true),
            (preview.BuyerName, preview.MayTakeEInvoice, preview.BuyerIdentified)
        );
        Assert.Equal(
            (20m, 20m, 20m, 20m),
            (preview.LaborSharePercent, preview.DefaultLaborSharePercent, preview.VatPercent, preview.DefaultVatPercent)
        );
        Assert.Equal([1m, 10m, 20m], preview.AllowedVatPercents);
        Assert.Equal((10_000m, 333.33m), (preview.Figures!.Total, preview.Figures.Vat));

        // What goes over the wire names the buyer and nothing that identifies them.
        var wire = JsonSerializer.Serialize(preview);
        Assert.DoesNotContain("12345678901", wire);
        Assert.DoesNotContain("Bağdat", wire);
    }

    [RequiresDockerFact]
    public async Task ThePreview_IsFiguredAgain_AtTheShareAndRateBeingTyped()
    {
        var tenant = await TenantAsync();
        var fisId = await SoldAsync(tenant);

        var preview = (await PreviewAsync(tenant, fisId, share: 35m, vat: 10m)).Value;

        Assert.Equal(
            (35m, 20m, 10m, 20m),
            (preview.LaborSharePercent, preview.DefaultLaborSharePercent, preview.VatPercent, preview.DefaultVatPercent)
        );
        Assert.Equal(318.18m, preview.Figures!.Vat);
        // Nothing was issued by looking.
        await using var db = fixture.CreateContext(tenant.Owner);
        Assert.Empty(await db.Invoices.ToListAsync());
    }

    [RequiresDockerFact]
    public async Task WhileTheTenantHasNoShare_ThePreviewHasNoFiguresYet_AndTheIssueAsksForOne()
    {
        var tenant = await TenantAsync(also: s =>
            s.UpdateRule(null, TaxSchemes.DefaultOnlineItemName, Seller, new ShippingCarrier())
        );
        var fisId = await SoldAsync(tenant);

        var preview = (await PreviewAsync(tenant, fisId)).Value;

        Assert.Null(preview.Figures);
        Assert.Null(preview.LaborSharePercent);
        Assert.Null(preview.DefaultLaborSharePercent);
        Assert.Equal(InvoicingErrors.SaleLaborShareRequired, (await IssueAsync(tenant, fisId)).Error);
        Assert.True((await IssueAsync(tenant, fisId, share: 25m)).IsSuccess);
    }

    [RequiresDockerFact]
    public async Task AFisThatIsNoPlainSale_IsRefusedWithItsOwnReason_ByThePreviewAndTheIssueAlike()
    {
        var tenant = await TenantAsync();
        var walkIn = await SoldAsync(tenant, "2026-00002", withCounterparty: false);
        var exchange = await SoldAsync(
            tenant,
            "2026-00003",
            tenders: [FisLines.Taken(4_000m), FisLines.Taken(6_000m, pureGoldGrams: 1m)]
        );

        Assert.Equal(InvoicingErrors.SaleCounterpartyRequired, (await PreviewAsync(tenant, walkIn)).Error);
        Assert.Equal(InvoicingErrors.SaleCounterpartyRequired, (await IssueAsync(tenant, walkIn)).Error);
        Assert.Equal(InvoicingErrors.SaleNotASale, (await PreviewAsync(tenant, exchange)).Error);
        Assert.Equal(InvoicingErrors.SaleNotASale, (await IssueAsync(tenant, exchange)).Error);

        await using var db = fixture.CreateContext(tenant.Owner);
        Assert.Empty(await db.Invoices.ToListAsync());
    }

    [RequiresDockerFact]
    public async Task ACompanyWithoutATaxNumberOnItsCard_IsRefused_UntilTheCardIsFixed()
    {
        var tenant = await TenantAsync(counterparty: c =>
        {
            c.Type = CounterpartyType.Corporate;
            c.NationalId = null;
            c.TaxNumber = null;
        });
        var fisId = await SoldAsync(tenant);

        Assert.Equal(InvoicingErrors.SaleCounterpartyTaxNumberInvalid, (await PreviewAsync(tenant, fisId)).Error);
        Assert.Equal(InvoicingErrors.SaleCounterpartyTaxNumberInvalid, (await IssueAsync(tenant, fisId)).Error);

        await using (var db = fixture.CreateContext(tenant.Owner))
        {
            (await db.Counterparties.SingleAsync()).TaxNumber = "9876543210";
            await db.SaveChangesAsync();
        }

        var preview = (await PreviewAsync(tenant, fisId)).Value;
        Assert.True(preview.MayTakeEInvoice);
        Assert.Equal(InvoiceKind.EInvoice, (await IssueAsync(tenant, fisId)).Value.Kind);
    }

    [RequiresDockerFact]
    public async Task APersonRegisteredForEInvoice_IsBilledAnEInvoice_UnderTheirTckn()
    {
        var tenant = await TenantAsync(InvoicingMode.PayFlexLive);
        var fisId = await SoldAsync(tenant);
        var payFlex = new FakePayFlex { Mailboxes = { ["12345678901"] = "urn:mail:defaultpk@demir.com" } };

        var issued = await IssueAsync(tenant, fisId, payFlex: payFlex, allowLive: true);

        // The card says a person, not a company — their TCKN is asked about all the same, and a registered one has to
        // be sent an e-Fatura, to the mailbox GİB has for it.
        Assert.Equal(["12345678901"], payFlex.MailboxesAsked);
        Assert.Equal(InvoiceKind.EInvoice, issued.Value.Kind);
        var sent = Assert.Single(payFlex.Sent);
        Assert.Equal(
            ("KGF", "urn:mail:defaultpk@demir.com", "12345678901"),
            (sent.Prefix, sent.ReceiverAlias, sent.Buyer.IdentityNumber)
        );
    }

    [RequiresDockerFact]
    public async Task APersonNotRegisteredForEInvoice_IsBilledAnEArchive_AfterBeingAskedAbout()
    {
        var tenant = await TenantAsync(InvoicingMode.PayFlexLive);
        var fisId = await SoldAsync(tenant);
        var payFlex = new FakePayFlex();

        var issued = await IssueAsync(tenant, fisId, payFlex: payFlex, allowLive: true);

        Assert.Equal(["12345678901"], payFlex.MailboxesAsked);
        Assert.Equal(InvoiceKind.EArchive, issued.Value.Kind);
        Assert.Equal("KGA", Assert.Single(payFlex.Sent).Prefix);
    }

    [RequiresDockerFact]
    public async Task APersonWithNoTckn_IsNeverAskedAbout_AndIsBilledAnEArchive()
    {
        var tenant = await TenantAsync(InvoicingMode.PayFlexLive, counterparty: c => c.NationalId = null);
        var fisId = await SoldAsync(tenant);
        var payFlex = new FakePayFlex();

        var issued = await IssueAsync(tenant, fisId, payFlex: payFlex, allowLive: true);

        // GİB's unidentified person has no mailbox to find.
        Assert.Empty(payFlex.MailboxesAsked);
        Assert.Equal(InvoiceKind.EArchive, issued.Value.Kind);
        Assert.Equal(InvoiceBuyer.UnidentifiedPerson, Assert.Single(payFlex.Sent).Buyer.IdentityNumber);
    }

    [RequiresDockerFact]
    public async Task InPayFlexsTestEnvironment_NoTcknIsAskedAbout_ItNamesNoRealPerson()
    {
        var tenant = await TenantAsync(InvoicingMode.PayFlexTest);
        var fisId = await SoldAsync(tenant);
        var payFlex = new FakePayFlex { Mailboxes = { ["12345678901"] = "urn:mail:defaultpk@demir.com" } };

        var issued = await IssueAsync(tenant, fisId, payFlex: payFlex);

        // The test service hears of a stand-in, from the first question on: a real TCKN never reaches it.
        Assert.Empty(payFlex.MailboxesAsked);
        Assert.Equal(InvoiceKind.EArchive, issued.Value.Kind);
    }

    [RequiresDockerFact]
    public async Task WithoutACounterPrefix_NoFisIsInvoiced_AndThePreviewSaysSoBeforeTheIssueDoes()
    {
        var tenant = await TenantAsync(
            InvoicingMode.PayFlexTest,
            also: s =>
                s.SetPayFlexAccount(
                    s.PayFlexAccount! with
                    {
                        CounterEArchivePrefix = null,
                    },
                    s.PayFlexProtectedPassword!,
                    Now
                )
        );
        var fisId = await SoldAsync(tenant);
        var payFlex = new FakePayFlex();

        // The preview and the button cannot disagree: whoever the buyer, the same refusal, before PayFlex is asked.
        Assert.Equal(InvoicingErrors.PayFlexCounterPrefixMissing, (await PreviewAsync(tenant, fisId)).Error);
        Assert.Equal(
            InvoicingErrors.PayFlexCounterPrefixMissing,
            (await IssueAsync(tenant, fisId, payFlex: payFlex)).Error
        );
        Assert.Empty(payFlex.MailboxesAsked);
        Assert.Empty(payFlex.Sent);
    }

    [RequiresDockerFact]
    public async Task AModeMovedSinceTheDialogOpened_IsRefused_RatherThanIssuedInAnother()
    {
        var tenant = await TenantAsync();
        var fisId = await SoldAsync(tenant);

        var refused = await IssueAsync(tenant, fisId, confirmed: InvoicingMode.PayFlexTest);

        Assert.Equal(InvoicingErrors.ModeChanged, refused.Error);
    }

    [RequiresDockerFact]
    public async Task AFisThatDoesNotExist_IsNotFound()
    {
        var tenant = await TenantAsync();

        Assert.Equal(SaleErrors.NotFound(987_654).Code, (await PreviewAsync(tenant, 987_654)).Error.Code);
        Assert.Equal(SaleErrors.NotFound(987_654).Code, (await IssueAsync(tenant, 987_654)).Error.Code);
    }

    [RequiresDockerFact]
    public async Task AnotherTenantsFis_IsNotFound()
    {
        var tenant = await TenantAsync();
        var stranger = await TenantAsync();
        var fisId = await SoldAsync(tenant);

        Assert.Equal(SaleErrors.NotFound(fisId).Code, (await PreviewAsync(stranger, fisId)).Error.Code);
        Assert.Equal(SaleErrors.NotFound(fisId).Code, (await IssueAsync(stranger, fisId)).Error.Code);
    }

    /// <summary>A stock officer of the tenant's store, with a real account — a drawer is assigned to a user that exists.</summary>
    private async Task<FakeCurrentUser> StockOfficerAsync(Seeded tenant, int? assignedTo)
    {
        await using var db = fixture.CreateContext(tenant.Owner);
        var name = $"stk{Guid.NewGuid():N}"[..16];
        var account = new ApplicationUser
        {
            UserName = name,
            NormalizedUserName = name.ToUpperInvariant(),
            Email = $"{name}@example.com",
            NormalizedEmail = $"{name}@EXAMPLE.COM".ToUpperInvariant(),
            TenantId = tenant.Owner.TenantId,
        };
        db.Users.Add(account);
        await db.SaveChangesAsync();

        if (assignedTo is { } drawerId)
        {
            var drawer = await db.Vaults.Include(v => v.AssignedUsers).SingleAsync(v => v.Id == drawerId);
            drawer.AssignedUsers.Add(new VaultUser { UserId = account.Id });
            await db.SaveChangesAsync();
        }

        return new FakeCurrentUser
        {
            TenantId = tenant.Owner.TenantId,
            Role = AppRoles.StockOfficer,
            UserId = account.Id,
            StoreId = tenant.StoreId,
        };
    }

    [RequiresDockerFact]
    public async Task AStockOfficer_InvoicesAFisOfADrawerTheyWork_AndNoOther()
    {
        var tenant = await TenantAsync();
        var officer = await StockOfficerAsync(tenant, assignedTo: tenant.DrawerId);
        var theirs = await SoldAsync(tenant, "2026-00001");
        var anothers = await SoldAsync(tenant, "2026-00002", drawerId: tenant.OtherDrawerId);

        Assert.True((await PreviewAsync(tenant, theirs, officer)).IsSuccess);
        Assert.Equal(InvoiceStatus.Issued, (await IssueAsync(tenant, theirs, officer)).Value.Status);

        Assert.Equal(VaultErrors.NotAssigned, (await PreviewAsync(tenant, anothers, officer)).Error);
        Assert.Equal(VaultErrors.NotAssigned, (await IssueAsync(tenant, anothers, officer)).Error);
        await using var db = fixture.CreateContext(officer);
        Assert.Equal(VaultErrors.NotAssigned, (await ShownAsync(db, officer, anothers)).Error);
        Assert.Equal(
            VaultErrors.NotAssigned,
            (
                await new GetSaleInvoiceFileQueryHandler(
                    Files(db, new RecordingRenderer()),
                    Reader(db, officer),
                    officer
                ).Handle(new GetSaleInvoiceFileQuery(anothers), CancellationToken.None)
            ).Error
        );
        Assert.Equal(VaultErrors.NotAssigned, (await RefreshedAsync(db, officer, anothers)).Error);
    }

    private static InvoiceFiles Files(
        ApplicationDbContext db,
        IDemoInvoiceRenderer renderer,
        IPayFlexClient? payFlex = null
    )
    {
        var client = payFlex ?? new FakePayFlex();
        return new InvoiceFiles(SettingsOf(db), client, renderer);
    }

    [RequiresDockerFact]
    public async Task TheDemosPdf_IsDrawnForTheCustomerAsTheirCardIsNow_AndNamesTheFis()
    {
        var tenant = await TenantAsync();
        var fisId = await SoldAsync(tenant);
        var issued = (await IssueAsync(tenant, fisId)).Value;
        var renderer = new RecordingRenderer();

        await using var db = fixture.CreateContext(tenant.Owner);
        var file = (
            await new GetSaleInvoiceFileQueryHandler(
                Files(db, renderer),
                Reader(db, tenant.Owner),
                tenant.Owner
            ).Handle(new GetSaleInvoiceFileQuery(fisId), CancellationToken.None)
        ).Value;

        Assert.Equal($"{issued.InvoiceNumber}.pdf", file.FileName);
        Assert.NotEmpty(file.Content);
        var drawn = renderer.Drawn!;
        Assert.Equal(
            (InvoiceSourceKind.SaleDocument, "2026-00001", Now),
            (drawn.Source, drawn.NumberOnInvoice, drawn.SoldAt)
        );
        Assert.Equal(
            ("12345678901", "Mehmet", "Demir"),
            (drawn.Buyer.IdentityNumber, drawn.Buyer.FirstName, drawn.Buyer.FamilyName)
        );
        Assert.False(drawn.Carrier.IsComplete);
    }

    [RequiresDockerFact]
    public async Task TheDemosPdf_IsStillDrawn_OnceTheCompanysTaxNumberHasGoneFromItsCard()
    {
        var tenant = await TenantAsync(counterparty: c =>
        {
            c.Type = CounterpartyType.Corporate;
            c.NationalId = null;
            c.TaxNumber = "1234567890";
        });
        var fisId = await SoldAsync(tenant);
        Assert.Equal(InvoiceStatus.Issued, (await IssueAsync(tenant, fisId)).Value.Status);

        // The card is edited afterwards. No new invoice would be issued to it — the one issued is no less there.
        await using (var db = fixture.CreateContext(tenant.Owner))
        {
            (await db.Counterparties.SingleAsync(c => c.Id == tenant.CounterpartyId)).TaxNumber = null;
            await db.SaveChangesAsync();
        }

        var renderer = new RecordingRenderer();
        await using var read = fixture.CreateContext(tenant.Owner);
        var file = await new GetSaleInvoiceFileQueryHandler(
            Files(read, renderer),
            Reader(read, tenant.Owner),
            tenant.Owner
        ).Handle(new GetSaleInvoiceFileQuery(fisId), CancellationToken.None);

        Assert.True(file.IsSuccess);
        Assert.Equal(("Mehmet Demir", "-"), (renderer.Drawn!.Buyer.Title, renderer.Drawn.Buyer.IdentityNumber));
    }

    [RequiresDockerFact]
    public async Task AFisWithNoInvoice_HasNoneToShowOrDownload()
    {
        var tenant = await TenantAsync();
        var fisId = await SoldAsync(tenant);

        await using var db = fixture.CreateContext(tenant.Owner);
        var reader = Reader(db, tenant.Owner);

        Assert.Equal(InvoicingErrors.NotInvoiced, (await ShownAsync(db, tenant.Owner, fisId)).Error);
        Assert.Equal(
            InvoicingErrors.NotInvoiced,
            (
                await new GetSaleInvoiceFileQueryHandler(
                    Files(db, new RecordingRenderer()),
                    reader,
                    tenant.Owner
                ).Handle(new GetSaleInvoiceFileQuery(fisId), CancellationToken.None)
            ).Error
        );
    }

    [RequiresDockerFact]
    public async Task ThroughPayFlex_ASaleInvoiceIsSentAsACounterSale_AndAskedAfterUntilDelivered()
    {
        var tenant = await TenantAsync(InvoicingMode.PayFlexTest);
        var fisId = await SoldAsync(tenant);
        var payFlex = new FakePayFlex();

        Assert.Equal(InvoiceStatus.Sent, (await IssueAsync(tenant, fisId, payFlex: payFlex)).Value.Status);
        var sent = Assert.Single(payFlex.Sent);
        Assert.Equal((InvoiceSourceKind.SaleDocument, "KGA"), (sent.Source, sent.Prefix));
        Assert.Null(sent.OnlineSale);
        // A test invoice names no real person.
        Assert.Equal(InvoiceBuyer.UnidentifiedPerson, sent.Buyer.IdentityNumber);

        await using var db = fixture.CreateContext(tenant.Owner);
        var refreshed = await RefreshedAsync(db, tenant.Owner, fisId, payFlex);
        Assert.Equal(InvoiceStatus.Issued, refreshed.Value.Invoice.Status);

        var shown = (await ShownAsync(db, tenant.Owner, fisId)).Value.Invoice;
        Assert.Equal((InvoiceStatus.Issued, "KGA2026000000001"), (shown.Status, shown.InvoiceNumber));
    }

    // ── What every screen that shows a sale is told ───────────────────────────────────────────────────────────────

    private async Task<SaleInvoiceBadgeDto?> ListBadgeAsync(Seeded tenant, int fisId, FakeCurrentUser? asUser = null)
    {
        var user = asUser ?? tenant.Owner;
        await using var db = fixture.CreateContext(user);
        var page = await new GetSalesQueryHandler(db, user, new SaleInvoiceBadges(db, user)).Handle(
            new GetSalesQuery(),
            CancellationToken.None
        );
        return page.Value.Items.Single(row => row.Id == fisId).Invoice;
    }

    private async Task<SaleInvoiceBadgeDto?> DetailBadgeAsync(Seeded tenant, int fisId, FakeCurrentUser? asUser = null)
    {
        var user = asUser ?? tenant.Owner;
        await using var db = fixture.CreateContext(user);
        var detail = await new GetSaleByIdQueryHandler(db, user, new SaleInvoiceBadges(db, user)).Handle(
            new GetSaleByIdQuery(fisId),
            CancellationToken.None
        );
        return detail.Value.Invoice;
    }

    [RequiresDockerFact]
    public async Task ASaleStillToBeInvoiced_IsOfferedToWhoeverMayIssue_OnTheListAndOnTheFis()
    {
        var tenant = await TenantAsync();
        var fisId = await SoldAsync(tenant);
        var expected = new SaleInvoiceBadgeDto(null, InvoicingMode.Simulation, null, CanIssue: true);

        Assert.Equal(expected, await ListBadgeAsync(tenant, fisId));
        Assert.Equal(expected, await DetailBadgeAsync(tenant, fisId));
    }

    [RequiresDockerFact]
    public async Task AnInvoicedSale_SaysSoEverywhere_AndIsOfferedToNobody()
    {
        var tenant = await TenantAsync();
        var fisId = await SoldAsync(tenant);
        var issued = (await IssueAsync(tenant, fisId)).Value;
        var expected = new SaleInvoiceBadgeDto(
            InvoiceStatus.Issued,
            InvoicingMode.Simulation,
            issued.InvoiceNumber,
            CanIssue: false
        );

        Assert.Equal(expected, await ListBadgeAsync(tenant, fisId));
        Assert.Equal(expected, await DetailBadgeAsync(tenant, fisId));
    }

    /// <summary>The store's own seller: a StoreStaff reads the drawers assigned to them.</summary>
    private async Task<FakeCurrentUser> SellerAsync(Seeded tenant)
    {
        var officer = await StockOfficerAsync(tenant, assignedTo: tenant.DrawerId);
        return new FakeCurrentUser
        {
            TenantId = officer.TenantId,
            Role = AppRoles.StoreStaff,
            UserId = officer.UserId,
            StoreId = officer.StoreId,
        };
    }

    [RequiresDockerFact]
    public async Task ASaleThatCannotBeInvoiced_SaysWhy_OnTheFis_ToWhoeverIssues()
    {
        var tenant = await TenantAsync();
        var walkIn = await SoldAsync(tenant, "2026-00002", withCounterparty: false);
        var exchange = await SoldAsync(
            tenant,
            "2026-00003",
            tenders: [FisLines.Taken(4_000m), FisLines.Taken(6_000m, pureGoldGrams: 1m)]
        );

        // A list has a row for each fiş and no room for reasons: it says nothing of an invoice there will not be.
        Assert.Null(await ListBadgeAsync(tenant, walkIn));
        Assert.Null(await ListBadgeAsync(tenant, exchange));

        // The fiş's own screen is where the button is looked for, and says why it is not there.
        Assert.Equal(Why(InvoicingErrors.SaleCounterpartyRequired), await DetailBadgeAsync(tenant, walkIn));
        Assert.Equal(Why(InvoicingErrors.SaleNotASale), await DetailBadgeAsync(tenant, exchange));

        // A seller issues nothing, and is told nothing about issuing.
        Assert.Null(await DetailBadgeAsync(tenant, walkIn, await SellerAsync(tenant)));

        static SaleInvoiceBadgeDto Why(Error refusal) =>
            new(null, InvoicingMode.Simulation, null, CanIssue: false, refusal.Code);
    }

    [RequiresDockerFact]
    public async Task AFisThatIsNoSale_SaysNothingOfInvoices()
    {
        var tenant = await TenantAsync();

        // Hurda bought for cash: nothing was sold, and nobody goes looking for its invoice.
        var purchase = await SoldAsync(
            tenant,
            "2026-00002",
            items: [FisLines.Given(6_000m)],
            tenders: [FisLines.Taken(6_000m, pureGoldGrams: 1m)]
        );

        // A sale taken back: it has no invoice to get, and its screen already says it was cancelled.
        var cancelled = await SoldAsync(tenant, "2026-00003", withCounterparty: false);
        await using (var db = fixture.CreateContext(tenant.Owner))
        {
            Assert.True((await db.SaleDocuments.SingleAsync(d => d.Id == cancelled)).Cancel(Now, null, "Ayşe"));
            await db.SaveChangesAsync();
        }

        Assert.Null(await ListBadgeAsync(tenant, purchase));
        Assert.Null(await DetailBadgeAsync(tenant, purchase));
        Assert.Null(await ListBadgeAsync(tenant, cancelled));
        Assert.Null(await DetailBadgeAsync(tenant, cancelled));
    }

    [RequiresDockerFact]
    public async Task ASeller_IsOfferedNoInvoiceToIssue_ButSeesOneThatWasIssued()
    {
        var tenant = await TenantAsync();
        var seller = await SellerAsync(tenant);
        var fisId = await SoldAsync(tenant);

        Assert.Null(await ListBadgeAsync(tenant, fisId, seller));
        Assert.Null(await DetailBadgeAsync(tenant, fisId, seller));

        var issued = (await IssueAsync(tenant, fisId)).Value;
        var expected = new SaleInvoiceBadgeDto(
            InvoiceStatus.Issued,
            InvoicingMode.Simulation,
            issued.InvoiceNumber,
            CanIssue: false
        );
        Assert.Equal(expected, await ListBadgeAsync(tenant, fisId, seller));
        Assert.Equal(expected, await DetailBadgeAsync(tenant, fisId, seller));
    }

    // ── A real invoice, and the mode the tenant is in now ────────────────────────────────────────────────────────────

    private async Task MoveToAsync(Seeded tenant, InvoicingMode mode)
    {
        await using var db = fixture.CreateContext(tenant.Owner);
        Assert.True((await db.InvoicingSettings.SingleAsync()).ChangeMode(mode).IsSuccess);
        await db.SaveChangesAsync();
    }

    [RequiresDockerFact]
    public async Task ARealInvoice_StaysTheFissInvoice_WhateverModeTheTenantMovesTo()
    {
        var tenant = await TenantAsync(InvoicingMode.PayFlexLive);
        var fisId = await SoldAsync(tenant);
        var delivered = new FakePayFlex
        {
            SendAnswer = new PayFlexAnswer(PayFlexOutcome.Delivered, "KGA2026000000001", 42, "https://view/1"),
        };
        Assert.Equal(
            InvoiceStatus.Issued,
            (await IssueAsync(tenant, fisId, payFlex: delivered, allowLive: true)).Value.Status
        );

        // The owner leaves live — the account replaced, the demo tried out. What went to GİB is no less the fiş's invoice.
        await MoveToAsync(tenant, InvoicingMode.Simulation);

        // Every screen still says so, and says it is a real one — not the demo the tenant is in now.
        var real = new SaleInvoiceBadgeDto(
            InvoiceStatus.Issued,
            InvoicingMode.PayFlexLive,
            "KGA2026000000001",
            CanIssue: false
        );
        Assert.Equal(real, await ListBadgeAsync(tenant, fisId));
        Assert.Equal(real, await DetailBadgeAsync(tenant, fisId));

        // And the fiş gets no second invoice beside it, in any mode.
        Assert.Equal(InvoicingErrors.AlreadyInvoiced, (await IssueAsync(tenant, fisId)).Error);
        Assert.Equal(InvoicingErrors.AlreadyInvoiced, (await PreviewAsync(tenant, fisId)).Error);

        await using var db = fixture.CreateContext(tenant.Owner);
        var shown = (await ShownAsync(db, tenant.Owner, fisId)).Value;
        Assert.Equal(
            (InvoicingMode.PayFlexLive, "KGA2026000000001"),
            (shown.Invoice.Mode, shown.Invoice.InvoiceNumber)
        );
        // The badge beside it is the one the lists just read: the dialog and the row behind it cannot say two things.
        Assert.Equal(real, shown.Badge);
        Assert.Equal(1, await db.Invoices.CountAsync());
    }

    [RequiresDockerFact]
    public async Task OfADemoInvoiceAndARealOne_TheRealOneIsTheFissInvoice()
    {
        // A tenant with a live account, trying the demo out first.
        var tenant = await TenantAsync(InvoicingMode.PayFlexLive);
        var fisId = await SoldAsync(tenant);
        await MoveToAsync(tenant, InvoicingMode.Simulation);
        Assert.StartsWith("DEMO-", (await IssueAsync(tenant, fisId)).Value.InvoiceNumber);

        // The demo never stood in the way of a real invoice.
        await MoveToAsync(tenant, InvoicingMode.PayFlexLive);
        var delivered = new FakePayFlex
        {
            SendAnswer = new PayFlexAnswer(PayFlexOutcome.Delivered, "KGA2026000000002", 43, "https://view/2"),
        };
        Assert.Equal(
            InvoiceStatus.Issued,
            (await IssueAsync(tenant, fisId, payFlex: delivered, allowLive: true)).Value.Status
        );

        // Back in the demo the fiş has two rows, and one invoice: the real one.
        await MoveToAsync(tenant, InvoicingMode.Simulation);

        var real = new SaleInvoiceBadgeDto(
            InvoiceStatus.Issued,
            InvoicingMode.PayFlexLive,
            "KGA2026000000002",
            CanIssue: false
        );
        Assert.Equal(real, await ListBadgeAsync(tenant, fisId));
        Assert.Equal(real, await DetailBadgeAsync(tenant, fisId));

        await using var db = fixture.CreateContext(tenant.Owner);
        var shown = (await ShownAsync(db, tenant.Owner, fisId)).Value;
        Assert.Equal("KGA2026000000002", shown.Invoice.InvoiceNumber);
        Assert.Equal(real, shown.Badge);
        Assert.Equal(2, await db.Invoices.CountAsync());
    }

    [RequiresDockerFact]
    public async Task ARefusedRealInvoice_BindsNothing_OnceTheTenantHasMovedOn()
    {
        var tenant = await TenantAsync(InvoicingMode.PayFlexLive);
        var fisId = await SoldAsync(tenant);
        var refusing = new FakePayFlex
        {
            SendAnswer = new PayFlexAnswer(PayFlexOutcome.Refused, Code: "1200", Reason: "Alıcı hatalı"),
        };
        Assert.True((await IssueAsync(tenant, fisId, payFlex: refusing, allowLive: true)).IsFailure);

        await MoveToAsync(tenant, InvoicingMode.Simulation);

        // Nothing of it stands at PayFlex: in the demo the fiş is simply not invoiced yet.
        Assert.Equal(
            new SaleInvoiceBadgeDto(null, InvoicingMode.Simulation, null, CanIssue: true),
            await ListBadgeAsync(tenant, fisId)
        );
        Assert.StartsWith("DEMO-", (await IssueAsync(tenant, fisId)).Value.InvoiceNumber);
    }

    [RequiresDockerFact]
    public async Task ARefusedInvoice_IsShownAsRefused_AndMayBeIssuedAgain()
    {
        var tenant = await TenantAsync(InvoicingMode.PayFlexTest);
        var fisId = await SoldAsync(tenant);
        var refusing = new FakePayFlex
        {
            SendAnswer = new PayFlexAnswer(PayFlexOutcome.Refused, Code: "1200", Reason: "Alıcı hatalı"),
        };

        Assert.True((await IssueAsync(tenant, fisId, payFlex: refusing)).IsFailure);

        Assert.Equal(
            new SaleInvoiceBadgeDto(InvoiceStatus.Failed, InvoicingMode.PayFlexTest, null, CanIssue: true),
            await ListBadgeAsync(tenant, fisId)
        );
        Assert.Equal(InvoiceStatus.Sent, (await IssueAsync(tenant, fisId)).Value.Status);
        Assert.Equal(2, (await TheInvoiceAsync(tenant)).Attempt);
    }

    // ── What the invoice dialog is answered with ───────────────────────────────────────────────────────────────────
    //
    // The dialog sits over a list and tells it what became of the fiş's invoice. It used to make that badge itself,
    // out of the invoice's status; the three endpoints it calls now hand the list's own badge back with the invoice.

    [RequiresDockerFact]
    public async Task IssuingAskingAfterAndReadingAnInvoice_EachAnswerWithTheBadgeTheListNowReads()
    {
        var tenant = await TenantAsync(InvoicingMode.PayFlexTest);
        var fisId = await SoldAsync(tenant);
        var payFlex = new FakePayFlex();

        // Issued: sent, and PayFlex has not said yet.
        var issued = (await IssuedAsync(tenant, fisId, payFlex: payFlex)).Value;
        Assert.Equal(
            new SaleInvoiceBadgeDto(
                InvoiceStatus.Sent,
                InvoicingMode.PayFlexTest,
                issued.Invoice.InvoiceNumber,
                CanIssue: false
            ),
            issued.Badge
        );
        Assert.Equal(await ListBadgeAsync(tenant, fisId), issued.Badge);

        // Asked after: delivered.
        await using var db = fixture.CreateContext(tenant.Owner);
        var refreshed = (await RefreshedAsync(db, tenant.Owner, fisId, payFlex)).Value;
        Assert.Equal(
            new SaleInvoiceBadgeDto(
                InvoiceStatus.Issued,
                InvoicingMode.PayFlexTest,
                "KGA2026000000001",
                CanIssue: false
            ),
            refreshed.Badge
        );
        Assert.Equal(await ListBadgeAsync(tenant, fisId), refreshed.Badge);

        // Read again, by the dialog's next opening.
        var shown = (await ShownAsync(db, tenant.Owner, fisId)).Value;
        Assert.Equal(refreshed.Badge, shown.Badge);
        Assert.Equal(
            (shown.Invoice.Status, shown.Invoice.Mode, shown.Invoice.InvoiceNumber),
            (shown.Badge.Status, shown.Badge.Mode, shown.Badge.InvoiceNumber)
        );
    }

    [RequiresDockerFact]
    public async Task ARefusedInvoice_IsOfferedAgainOnlyWhereTheFisCanStillBeInvoiced()
    {
        var tenant = await TenantAsync(InvoicingMode.PayFlexTest);
        var fisId = await SoldAsync(tenant);
        var refusing = new FakePayFlex
        {
            SendAnswer = new PayFlexAnswer(PayFlexOutcome.Refused, Code: "1200", Reason: "Alıcı hatalı"),
        };
        Assert.True((await IssueAsync(tenant, fisId, payFlex: refusing)).IsFailure);

        // Refused, and the fiş is still a plain sale to a customer: whoever issues may try again.
        await using (var db = fixture.CreateContext(tenant.Owner))
        {
            var shown = (await ShownAsync(db, tenant.Owner, fisId)).Value;
            Assert.Equal(
                new SaleInvoiceBadgeDto(InvoiceStatus.Failed, InvoicingMode.PayFlexTest, null, CanIssue: true),
                shown.Badge
            );
            Assert.Equal(await ListBadgeAsync(tenant, fisId), shown.Badge);
        }

        // The customer is taken off the fiş meanwhile. The invoice is as refused as it was — and no longer anyone's to
        // issue: the answer the status alone could not give, and the one the list gives.
        await using (var db = fixture.CreateContext(tenant.Owner))
        {
            await db
                .SaleDocuments.Where(d => d.Id == fisId)
                .ExecuteUpdateAsync(s => s.SetProperty(d => d.CounterpartyId, (int?)null));

            var shown = (await ShownAsync(db, tenant.Owner, fisId)).Value;
            Assert.Equal(InvoiceStatus.Failed, shown.Invoice.Status);
            Assert.Equal(
                new SaleInvoiceBadgeDto(InvoiceStatus.Failed, InvoicingMode.PayFlexTest, null, CanIssue: false),
                shown.Badge
            );
            Assert.Equal(await ListBadgeAsync(tenant, fisId), shown.Badge);
        }
    }

    [RequiresDockerFact]
    public async Task AStockOfficer_IsAnsweredAsTheirOwnListWouldBe()
    {
        var tenant = await TenantAsync(InvoicingMode.PayFlexTest);
        var officer = await StockOfficerAsync(tenant, assignedTo: tenant.DrawerId);
        var fisId = await SoldAsync(tenant);
        var refusing = new FakePayFlex
        {
            SendAnswer = new PayFlexAnswer(PayFlexOutcome.Refused, Code: "1200", Reason: "Alıcı hatalı"),
        };
        Assert.True((await IssueAsync(tenant, fisId, officer, refusing)).IsFailure);

        await using var db = fixture.CreateContext(officer);
        var shown = (await ShownAsync(db, officer, fisId)).Value;

        // They work the fiş's drawer and they issue: the refused invoice is theirs to try again, as their list says.
        Assert.True(shown.Badge.CanIssue);
        Assert.Equal(await ListBadgeAsync(tenant, fisId, officer), shown.Badge);
    }

    /// <summary>
    /// Writes movements onto the tenant's customer's account, opening it on the first call — through the ledger's one
    /// writer, as every real movement is: the entry and the balance it moves are one fact, and the ledger's
    /// "bakiye" is counted back from that balance.
    /// </summary>
    private async Task OnTheLedgerAsync(
        Seeded tenant,
        params (CurrentAccountEntryType Type, CurrentAccountSourceKind Source, int? SourceId)[] movements
    )
    {
        await using var db = fixture.CreateContext(tenant.Owner);
        var account = await db.CurrentAccounts.SingleOrDefaultAsync(a => a.CounterpartyId == tenant.CounterpartyId);
        if (account is null)
        {
            account = CurrentAccount.Open(tenant.CounterpartyId);
            account.TenantId = tenant.Owner.TenantId!.Value;
            db.CurrentAccounts.Add(account);
            await db.SaveChangesAsync();
        }

        foreach (var (type, source, sourceId) in movements)
        {
            var entry = CurrentAccountEntry.Create(
                account.Id,
                SettlementUnit.TRY,
                1_000m,
                type,
                new CurrentAccountEntryContext(Now, null, "Ayşe", source, sourceId),
                LedgerDirection.Debit
            );
            entry.TenantId = tenant.Owner.TenantId!.Value;
            await LedgerPosting.ApplyAsync(db, entry, CancellationToken.None);
        }

        await db.SaveChangesAsync();
    }

    private async Task<IReadOnlyCollection<CurrentAccountEntryDto>> LedgerAsync(
        Seeded tenant,
        FakeCurrentUser? asUser = null
    )
    {
        var user = asUser ?? tenant.Owner;
        await using var db = fixture.CreateContext(user);
        var page = await new GetCurrentAccountEntriesQueryHandler(db, user, new SaleInvoiceBadges(db, user)).Handle(
            new GetCurrentAccountEntriesQuery { CounterpartyId = tenant.CounterpartyId },
            CancellationToken.None
        );
        return page.Value.Items;
    }

    [RequiresDockerFact]
    public async Task ASaleOnAccount_CarriesItsInvoiceOntoTheCustomersLedger_AndACollectionCarriesNone()
    {
        var tenant = await TenantAsync();
        var fisId = await SoldAsync(tenant);

        // The fiş's own veresiye, the correction a cancellation would write beside it, and a collection typed by hand.
        await OnTheLedgerAsync(
            tenant,
            (CurrentAccountEntryType.Sale, CurrentAccountSourceKind.SaleDocument, fisId),
            (CurrentAccountEntryType.Adjustment, CurrentAccountSourceKind.SaleDocument, fisId),
            (CurrentAccountEntryType.Collection, CurrentAccountSourceKind.Manual, null)
        );

        var entries = await LedgerAsync(tenant);

        Assert.Equal(
            new SaleInvoiceBadgeDto(null, InvoicingMode.Simulation, null, CanIssue: true),
            entries.Single(e => e.EntryType == CurrentAccountEntryType.Sale).Invoice
        );
        Assert.Null(entries.Single(e => e.EntryType == CurrentAccountEntryType.Adjustment).Invoice);
        Assert.Null(entries.Single(e => e.EntryType == CurrentAccountEntryType.Collection).Invoice);
    }

    [RequiresDockerFact]
    public async Task OnTheLedger_AFisOfADrawerTheReaderDoesNotWork_SaysNothingOfItsInvoice()
    {
        var tenant = await TenantAsync();
        var officer = await StockOfficerAsync(tenant, assignedTo: tenant.DrawerId);
        var theirs = await SoldAsync(tenant, "2026-00001");
        var anothers = await SoldAsync(tenant, "2026-00002", drawerId: tenant.OtherDrawerId);
        var invoiced = await SoldAsync(tenant, "2026-00003", drawerId: tenant.OtherDrawerId);
        Assert.True((await IssueAsync(tenant, invoiced)).IsSuccess);

        // The ledger is the customer's, not a drawer's: all three debts are on it, whoever reads it.
        await OnTheLedgerAsync(
            tenant,
            (CurrentAccountEntryType.Sale, CurrentAccountSourceKind.SaleDocument, theirs),
            (CurrentAccountEntryType.Sale, CurrentAccountSourceKind.SaleDocument, anothers),
            (CurrentAccountEntryType.Sale, CurrentAccountSourceKind.SaleDocument, invoiced)
        );

        var read = (await LedgerAsync(tenant, officer)).ToDictionary(e => e.SourceId!.Value, e => e.Invoice);

        Assert.Equal(new SaleInvoiceBadgeDto(null, InvoicingMode.Simulation, null, CanIssue: true), read[theirs]);
        // Neither offered, nor told of an invoice whose every endpoint would refuse them.
        Assert.Null(read[anothers]);
        Assert.Null(read[invoiced]);
        // The owner reads every drawer, and is told of all three.
        Assert.All((await LedgerAsync(tenant)).Select(e => e.Invoice), Assert.NotNull);
    }
}
