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
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Customers;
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

    /// <summary>A shop of its own: a store with two drawers, a customer with a card, and invoicing set up in a mode.</summary>
    private sealed record Shop(FakeCurrentUser Owner, int StoreId, int DrawerId, int OtherDrawerId, int CustomerId);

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

    /// <summary>The demo's renderer, keeping what it was asked to draw.</summary>
    private sealed class RecordingRenderer : IDemoInvoiceRenderer
    {
        public DemoInvoice? Drawn { get; private set; }

        public byte[] Render(DemoInvoice invoice)
        {
            Drawn = invoice;
            return "%PDF-1.7 demo"u8.ToArray();
        }
    }

    private async Task<Shop> ShopAsync(
        InvoicingMode mode = InvoicingMode.Simulation,
        Action<InvoicingSettings>? also = null,
        Action<Customer>? customer = null
    )
    {
        int tenantId;
        await using (var db = fixture.CreateContext())
        {
            var tenant = new Tenant { Name = $"Shop {Guid.NewGuid():N}"[..20] };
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

        var card = new Customer
        {
            TenantId = tenantId,
            FullName = "Mehmet Demir",
            Type = CustomerType.Individual,
            NationalId = "12345678901",
            Address = "Bağdat Cad. 10",
            City = "İstanbul",
        };
        customer?.Invoke(card);
        own.Customers.Add(card);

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

        return new Shop(owner, store.Id, drawer.Id, otherDrawer.Id, card.Id);
    }

    /// <summary>Ten grams of 24 ayar bar out of the drawer at 1.000 TL a gram, paid in cash: a 10.000 TL gold sale.</summary>
    private static SaleDocumentItem[] ABar() =>
        [
            SaleDocumentItem.ForValuable(
                ValuableRef.GoldBar(Karat.Karat24),
                LinePricing.Of(PriceBasis.PerUnit, 10m, 1_000m),
                pureGoldGrams: 10m,
                fineValue: 10m
            ),
        ];

    /// <summary>Rings a fiş up in the shop — a plain 10.000 TL gold sale to its customer unless told otherwise.</summary>
    private async Task<int> SoldAsync(
        Shop shop,
        string no = "2026-00001",
        bool withCustomer = true,
        SaleDocumentItem[]? items = null,
        SaleDocumentTender[]? tenders = null,
        int? drawerId = null
    )
    {
        items ??= ABar();
        var fis = SaleDocument.Complete(
            no,
            shop.StoreId,
            drawerId ?? shop.DrawerId,
            withCustomer ? shop.CustomerId : null,
            DisplayCurrency.TRY,
            SaleKind.Gold,
            items,
            tenders ?? [FisLines.Taken(items.Sum(i => i.LineTotal))],
            LedgerResidual.InMoney(SettlementUnit.TRY, 0m),
            new SaleSeal(1_000m, PureGoldRateSource.Feed, null, 0m),
            new SaleDocumentContext(Now, null, "Ayşe")
        );
        fis.TenantId = shop.Owner.TenantId!.Value;

        await using var db = fixture.CreateContext(shop.Owner);
        db.SaleDocuments.Add(fis);
        await db.SaveChangesAsync();
        _fisler.Add(fis.Id);
        return fis.Id;
    }

    private static InvoiceIssuer Issuer(ApplicationDbContext db, IPayFlexClient? payFlex = null) =>
        new(
            db,
            payFlex ?? new FakePayFlex(),
            new NoChannel(),
            Protector,
            new SqlInvoiceLock(db),
            Microsoft.Extensions.Options.Options.Create(new InvoicingOptions()),
            new FixedTimeProvider(Now),
            NullLogger<InvoiceIssuer>.Instance
        );

    private async Task<Result<InvoiceStateDto>> IssueAsync(
        Shop shop,
        int fisId,
        FakeCurrentUser? asUser = null,
        IPayFlexClient? payFlex = null,
        decimal? share = null,
        decimal? vat = null,
        InvoicingMode? confirmed = null
    )
    {
        var user = asUser ?? shop.Owner;
        await using var db = fixture.CreateContext(user);
        var mode = confirmed ?? (await db.InvoicingSettings.AsNoTracking().SingleAsync()).Mode;
        return await new IssueSaleInvoiceCommandHandler(
            Issuer(db, payFlex),
            new SaleInvoiceReader(db, user),
            user
        ).Handle(new IssueSaleInvoiceCommand(fisId, mode, share, vat), CancellationToken.None);
    }

    private async Task<Result<SaleInvoicePreviewDto>> PreviewAsync(
        Shop shop,
        int fisId,
        FakeCurrentUser? asUser = null,
        decimal? share = null,
        decimal? vat = null
    )
    {
        var user = asUser ?? shop.Owner;
        await using var db = fixture.CreateContext(user);
        return await new PreviewSaleInvoiceQueryHandler(Issuer(db), new SaleInvoiceReader(db, user), user).Handle(
            new PreviewSaleInvoiceQuery(fisId, share, vat),
            CancellationToken.None
        );
    }

    private async Task<Invoice> TheInvoiceAsync(Shop shop)
    {
        await using var db = fixture.CreateContext(shop.Owner);
        return await db.Invoices.AsNoTracking().SingleAsync();
    }

    [RequiresDockerFact]
    public async Task TheDemo_InvoicesAFis_AndASecondTapIsRefused()
    {
        var shop = await ShopAsync();
        var fisId = await SoldAsync(shop);

        var issued = (await IssueAsync(shop, fisId)).Value;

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
        Assert.Equal(InvoicingErrors.AlreadyInvoiced, (await IssueAsync(shop, fisId)).Error);

        var row = await TheInvoiceAsync(shop);
        Assert.Equal((fisId, "2026-00001", InvoiceOrigin.Manual), (row.SaleDocumentId, row.SourceNumber, row.Origin));
        Assert.Equal("Külçe Altın 24 Ayar (gr)", Assert.Single(row.Items).Name);
    }

    [RequiresDockerFact]
    public async Task TheShareAndTheRateTheIssuerChose_AreWhatIsIssued()
    {
        var shop = await ShopAsync();
        var fisId = await SoldAsync(shop);

        var issued = (await IssueAsync(shop, fisId, share: 35m, vat: 10m)).Value;

        Assert.Equal(
            (35m, 10m, 318.18m),
            (issued.Figures.LaborSharePercent, issued.Figures.VatPercent, issued.Figures.Vat)
        );
        var row = await TheInvoiceAsync(shop);
        Assert.Equal((35m, 10m, 3_181.82m), (row.LaborSharePercent, row.VatPercent, row.SpecialBase));
    }

    [RequiresDockerFact]
    public async Task TwoTapsAtOnce_LeaveOneInvoice()
    {
        var shop = await ShopAsync();
        var fisId = await SoldAsync(shop);

        var taps = await Task.WhenAll(IssueAsync(shop, fisId), IssueAsync(shop, fisId), IssueAsync(shop, fisId));

        Assert.Single(taps, tap => tap.IsSuccess);
        Assert.All(
            taps.Where(tap => tap.IsFailure),
            tap => Assert.Contains(tap.Error, new[] { InvoicingErrors.AlreadyInvoiced, InvoicingErrors.InProgress })
        );
        await using var db = fixture.CreateContext(shop.Owner);
        Assert.Equal(1, await db.Invoices.CountAsync());
    }

    [RequiresDockerFact]
    public async Task ThePreview_ShowsTheFiguresTheBuyerAndTheDefaults_AndNobodysIdentity()
    {
        var shop = await ShopAsync();
        var fisId = await SoldAsync(shop);

        var preview = (await PreviewAsync(shop, fisId)).Value;

        Assert.Equal((InvoicingMode.Simulation, TaxScheme.GoldSpecialBase), (preview.Mode, preview.Scheme));
        Assert.Equal(
            ("Mehmet Demir", false, true),
            (preview.BuyerName, preview.BuyerIsCompany, preview.BuyerIdentified)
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
        var shop = await ShopAsync();
        var fisId = await SoldAsync(shop);

        var preview = (await PreviewAsync(shop, fisId, share: 35m, vat: 10m)).Value;

        Assert.Equal(
            (35m, 20m, 10m, 20m),
            (preview.LaborSharePercent, preview.DefaultLaborSharePercent, preview.VatPercent, preview.DefaultVatPercent)
        );
        Assert.Equal(318.18m, preview.Figures!.Vat);
        // Nothing was issued by looking.
        await using var db = fixture.CreateContext(shop.Owner);
        Assert.Empty(await db.Invoices.ToListAsync());
    }

    [RequiresDockerFact]
    public async Task WhileTheShopHasNoShare_ThePreviewHasNoFiguresYet_AndTheIssueAsksForOne()
    {
        var shop = await ShopAsync(also: s => s.UpdateRule(null, Seller, new ShippingCarrier()));
        var fisId = await SoldAsync(shop);

        var preview = (await PreviewAsync(shop, fisId)).Value;

        Assert.Null(preview.Figures);
        Assert.Null(preview.LaborSharePercent);
        Assert.Null(preview.DefaultLaborSharePercent);
        Assert.Equal(InvoicingErrors.SaleLaborShareRequired, (await IssueAsync(shop, fisId)).Error);
        Assert.True((await IssueAsync(shop, fisId, share: 25m)).IsSuccess);
    }

    [RequiresDockerFact]
    public async Task AFisThatIsNoPlainSale_IsRefusedWithItsOwnReason_ByThePreviewAndTheIssueAlike()
    {
        var shop = await ShopAsync();
        var walkIn = await SoldAsync(shop, "2026-00002", withCustomer: false);
        var exchange = await SoldAsync(
            shop,
            "2026-00003",
            tenders: [FisLines.Taken(4_000m), FisLines.Taken(6_000m, pureGoldGrams: 1m)]
        );

        Assert.Equal(InvoicingErrors.SaleCustomerRequired, (await PreviewAsync(shop, walkIn)).Error);
        Assert.Equal(InvoicingErrors.SaleCustomerRequired, (await IssueAsync(shop, walkIn)).Error);
        Assert.Equal(InvoicingErrors.SaleNotASale, (await PreviewAsync(shop, exchange)).Error);
        Assert.Equal(InvoicingErrors.SaleNotASale, (await IssueAsync(shop, exchange)).Error);

        await using var db = fixture.CreateContext(shop.Owner);
        Assert.Empty(await db.Invoices.ToListAsync());
    }

    [RequiresDockerFact]
    public async Task ACompanyWithoutATaxNumberOnItsCard_IsRefused_UntilTheCardIsFixed()
    {
        var shop = await ShopAsync(customer: c =>
        {
            c.Type = CustomerType.Corporate;
            c.NationalId = null;
            c.TaxNumber = null;
        });
        var fisId = await SoldAsync(shop);

        Assert.Equal(InvoicingErrors.SaleCustomerTaxNumberInvalid, (await PreviewAsync(shop, fisId)).Error);
        Assert.Equal(InvoicingErrors.SaleCustomerTaxNumberInvalid, (await IssueAsync(shop, fisId)).Error);

        await using (var db = fixture.CreateContext(shop.Owner))
        {
            (await db.Customers.SingleAsync()).TaxNumber = "9876543210";
            await db.SaveChangesAsync();
        }

        var preview = (await PreviewAsync(shop, fisId)).Value;
        Assert.True(preview.BuyerIsCompany);
        Assert.Equal(InvoiceKind.EInvoice, (await IssueAsync(shop, fisId)).Value.Kind);
    }

    [RequiresDockerFact]
    public async Task AModeMovedSinceTheDialogOpened_IsRefused_RatherThanIssuedInAnother()
    {
        var shop = await ShopAsync();
        var fisId = await SoldAsync(shop);

        var refused = await IssueAsync(shop, fisId, confirmed: InvoicingMode.PayFlexTest);

        Assert.Equal(InvoicingErrors.ModeChanged, refused.Error);
    }

    [RequiresDockerFact]
    public async Task AFisThatDoesNotExist_IsNotFound()
    {
        var shop = await ShopAsync();

        Assert.Equal(SaleErrors.NotFound(987_654).Code, (await PreviewAsync(shop, 987_654)).Error.Code);
        Assert.Equal(SaleErrors.NotFound(987_654).Code, (await IssueAsync(shop, 987_654)).Error.Code);
    }

    [RequiresDockerFact]
    public async Task AnotherShopsFis_IsNotFound()
    {
        var shop = await ShopAsync();
        var stranger = await ShopAsync();
        var fisId = await SoldAsync(shop);

        Assert.Equal(SaleErrors.NotFound(fisId).Code, (await PreviewAsync(stranger, fisId)).Error.Code);
        Assert.Equal(SaleErrors.NotFound(fisId).Code, (await IssueAsync(stranger, fisId)).Error.Code);
    }

    /// <summary>A stock officer of the shop's store, with a real account — a drawer is assigned to a user that exists.</summary>
    private async Task<FakeCurrentUser> StockOfficerAsync(Shop shop, int? assignedTo)
    {
        await using var db = fixture.CreateContext(shop.Owner);
        var name = $"stk{Guid.NewGuid():N}"[..16];
        var account = new ApplicationUser
        {
            UserName = name,
            NormalizedUserName = name.ToUpperInvariant(),
            Email = $"{name}@example.com",
            NormalizedEmail = $"{name}@EXAMPLE.COM".ToUpperInvariant(),
            TenantId = shop.Owner.TenantId,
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
            TenantId = shop.Owner.TenantId,
            Role = AppRoles.StockOfficer,
            UserId = account.Id,
            StoreId = shop.StoreId,
        };
    }

    [RequiresDockerFact]
    public async Task AStockOfficer_InvoicesAFisOfADrawerTheyWork_AndNoOther()
    {
        var shop = await ShopAsync();
        var officer = await StockOfficerAsync(shop, assignedTo: shop.DrawerId);
        var theirs = await SoldAsync(shop, "2026-00001");
        var anothers = await SoldAsync(shop, "2026-00002", drawerId: shop.OtherDrawerId);

        Assert.True((await PreviewAsync(shop, theirs, officer)).IsSuccess);
        Assert.Equal(InvoiceStatus.Issued, (await IssueAsync(shop, theirs, officer)).Value.Status);

        Assert.Equal(VaultErrors.NotAssigned, (await PreviewAsync(shop, anothers, officer)).Error);
        Assert.Equal(VaultErrors.NotAssigned, (await IssueAsync(shop, anothers, officer)).Error);
        await using var db = fixture.CreateContext(officer);
        Assert.Equal(
            VaultErrors.NotAssigned,
            (
                await new GetSaleInvoiceQueryHandler(Issuer(db), new SaleInvoiceReader(db, officer), officer).Handle(
                    new GetSaleInvoiceQuery(anothers),
                    CancellationToken.None
                )
            ).Error
        );
        Assert.Equal(
            VaultErrors.NotAssigned,
            (
                await new GetSaleInvoiceFileQueryHandler(
                    Issuer(db),
                    Files(db, new RecordingRenderer()),
                    new SaleInvoiceReader(db, officer),
                    officer
                ).Handle(new GetSaleInvoiceFileQuery(anothers), CancellationToken.None)
            ).Error
        );
    }

    private static InvoiceFiles Files(
        ApplicationDbContext db,
        IDemoInvoiceRenderer renderer,
        IPayFlexClient? payFlex = null
    )
    {
        var client = payFlex ?? new FakePayFlex();
        return new InvoiceFiles(Issuer(db, client), client, renderer);
    }

    [RequiresDockerFact]
    public async Task TheDemosPdf_IsDrawnForTheCustomerAsTheirCardIsNow_AndNamesTheFis()
    {
        var shop = await ShopAsync();
        var fisId = await SoldAsync(shop);
        var issued = (await IssueAsync(shop, fisId)).Value;
        var renderer = new RecordingRenderer();

        await using var db = fixture.CreateContext(shop.Owner);
        var file = (
            await new GetSaleInvoiceFileQueryHandler(
                Issuer(db),
                Files(db, renderer),
                new SaleInvoiceReader(db, shop.Owner),
                shop.Owner
            ).Handle(new GetSaleInvoiceFileQuery(fisId), CancellationToken.None)
        ).Value;

        Assert.Equal($"{issued.InvoiceNumber}.pdf", file.FileName);
        Assert.NotEmpty(file.Content);
        var drawn = renderer.Drawn!;
        Assert.Equal(
            (InvoiceSourceKind.SaleDocument, "2026-00001", Now),
            (drawn.Source, drawn.SourceNumber, drawn.SoldAt)
        );
        Assert.Equal(
            ("12345678901", "Mehmet", "Demir"),
            (drawn.Buyer.IdentityNumber, drawn.Buyer.FirstName, drawn.Buyer.FamilyName)
        );
        Assert.False(drawn.Carrier.IsComplete);
    }

    [RequiresDockerFact]
    public async Task AFisWithNoInvoice_HasNoneToShowOrDownload()
    {
        var shop = await ShopAsync();
        var fisId = await SoldAsync(shop);

        await using var db = fixture.CreateContext(shop.Owner);
        var reader = new SaleInvoiceReader(db, shop.Owner);

        Assert.Equal(
            InvoicingErrors.NotInvoiced,
            (
                await new GetSaleInvoiceQueryHandler(Issuer(db), reader, shop.Owner).Handle(
                    new GetSaleInvoiceQuery(fisId),
                    CancellationToken.None
                )
            ).Error
        );
        Assert.Equal(
            InvoicingErrors.NotInvoiced,
            (
                await new GetSaleInvoiceFileQueryHandler(
                    Issuer(db),
                    Files(db, new RecordingRenderer()),
                    reader,
                    shop.Owner
                ).Handle(new GetSaleInvoiceFileQuery(fisId), CancellationToken.None)
            ).Error
        );
    }

    [RequiresDockerFact]
    public async Task ThroughPayFlex_ASaleInvoiceIsSentAsACounterSale_AndAskedAfterUntilDelivered()
    {
        var shop = await ShopAsync(InvoicingMode.PayFlexTest);
        var fisId = await SoldAsync(shop);
        var payFlex = new FakePayFlex();

        Assert.Equal(InvoiceStatus.Sent, (await IssueAsync(shop, fisId, payFlex: payFlex)).Value.Status);
        var sent = Assert.Single(payFlex.Sent);
        Assert.Equal((InvoiceSourceKind.SaleDocument, "KGA"), (sent.Source, sent.Prefix));
        Assert.Null(sent.OnlineSale);
        // A test invoice names no real person.
        Assert.Equal(InvoiceBuyer.UnidentifiedPerson, sent.Buyer.IdentityNumber);

        await using var db = fixture.CreateContext(shop.Owner);
        var refreshed = await new RefreshSaleInvoiceCommandHandler(
            Issuer(db, payFlex),
            new SaleInvoiceReader(db, shop.Owner),
            shop.Owner
        ).Handle(new RefreshSaleInvoiceCommand(fisId), CancellationToken.None);
        Assert.Equal(InvoiceStatus.Issued, refreshed.Value.Status);

        var shown = await new GetSaleInvoiceQueryHandler(
            Issuer(db, payFlex),
            new SaleInvoiceReader(db, shop.Owner),
            shop.Owner
        ).Handle(new GetSaleInvoiceQuery(fisId), CancellationToken.None);
        Assert.Equal((InvoiceStatus.Issued, "KGA2026000000001"), (shown.Value.Status, shown.Value.InvoiceNumber));
    }

    // ── What every screen that shows a sale is told ───────────────────────────────────────────────────────────────

    private async Task<SaleInvoiceBadgeDto?> ListBadgeAsync(Shop shop, int fisId, FakeCurrentUser? asUser = null)
    {
        var user = asUser ?? shop.Owner;
        await using var db = fixture.CreateContext(user);
        var page = await new GetSalesQueryHandler(db, user, new SaleInvoiceBadges(db, user)).Handle(
            new GetSalesQuery(),
            CancellationToken.None
        );
        return page.Value.Items.Single(row => row.Id == fisId).Invoice;
    }

    private async Task<SaleInvoiceBadgeDto?> DetailBadgeAsync(Shop shop, int fisId, FakeCurrentUser? asUser = null)
    {
        var user = asUser ?? shop.Owner;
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
        var shop = await ShopAsync();
        var fisId = await SoldAsync(shop);
        var expected = new SaleInvoiceBadgeDto(null, InvoicingMode.Simulation, null, CanIssue: true);

        Assert.Equal(expected, await ListBadgeAsync(shop, fisId));
        Assert.Equal(expected, await DetailBadgeAsync(shop, fisId));
    }

    [RequiresDockerFact]
    public async Task AnInvoicedSale_SaysSoEverywhere_AndIsOfferedToNobody()
    {
        var shop = await ShopAsync();
        var fisId = await SoldAsync(shop);
        var issued = (await IssueAsync(shop, fisId)).Value;
        var expected = new SaleInvoiceBadgeDto(
            InvoiceStatus.Issued,
            InvoicingMode.Simulation,
            issued.InvoiceNumber,
            CanIssue: false
        );

        Assert.Equal(expected, await ListBadgeAsync(shop, fisId));
        Assert.Equal(expected, await DetailBadgeAsync(shop, fisId));
    }

    [RequiresDockerFact]
    public async Task AFisThatCannotBeInvoiced_SaysNothingOfInvoices()
    {
        var shop = await ShopAsync();
        var walkIn = await SoldAsync(shop, "2026-00002", withCustomer: false);
        var exchange = await SoldAsync(
            shop,
            "2026-00003",
            tenders: [FisLines.Taken(4_000m), FisLines.Taken(6_000m, pureGoldGrams: 1m)]
        );

        Assert.Null(await ListBadgeAsync(shop, walkIn));
        Assert.Null(await DetailBadgeAsync(shop, walkIn));
        Assert.Null(await ListBadgeAsync(shop, exchange));
        Assert.Null(await DetailBadgeAsync(shop, exchange));
    }

    [RequiresDockerFact]
    public async Task ASeller_IsOfferedNoInvoiceToIssue_ButSeesOneThatWasIssued()
    {
        var shop = await ShopAsync();
        // The store's own seller: a StoreStaff reads the drawers assigned to them.
        var seller = await StockOfficerAsync(shop, assignedTo: shop.DrawerId) is var officer
            ? new FakeCurrentUser
            {
                TenantId = officer.TenantId,
                Role = AppRoles.StoreStaff,
                UserId = officer.UserId,
                StoreId = officer.StoreId,
            }
            : throw new InvalidOperationException();
        var fisId = await SoldAsync(shop);

        Assert.Null(await ListBadgeAsync(shop, fisId, seller));
        Assert.Null(await DetailBadgeAsync(shop, fisId, seller));

        var issued = (await IssueAsync(shop, fisId)).Value;
        var expected = new SaleInvoiceBadgeDto(
            InvoiceStatus.Issued,
            InvoicingMode.Simulation,
            issued.InvoiceNumber,
            CanIssue: false
        );
        Assert.Equal(expected, await ListBadgeAsync(shop, fisId, seller));
        Assert.Equal(expected, await DetailBadgeAsync(shop, fisId, seller));
    }

    [RequiresDockerFact]
    public async Task ARefusedInvoice_IsShownAsRefused_AndMayBeIssuedAgain()
    {
        var shop = await ShopAsync(InvoicingMode.PayFlexTest);
        var fisId = await SoldAsync(shop);
        var refusing = new FakePayFlex
        {
            SendAnswer = new PayFlexAnswer(PayFlexOutcome.Refused, Code: "1200", Reason: "Alıcı hatalı"),
        };

        Assert.True((await IssueAsync(shop, fisId, payFlex: refusing)).IsFailure);

        Assert.Equal(
            new SaleInvoiceBadgeDto(InvoiceStatus.Failed, InvoicingMode.PayFlexTest, null, CanIssue: true),
            await ListBadgeAsync(shop, fisId)
        );
        Assert.Equal(InvoiceStatus.Sent, (await IssueAsync(shop, fisId)).Value.Status);
        Assert.Equal(2, (await TheInvoiceAsync(shop)).Attempt);
    }

    /// <summary>Writes movements onto the shop's customer's account, opening it on the first call.</summary>
    private async Task OnTheLedgerAsync(
        Shop shop,
        params (CurrentAccountEntryType Type, CurrentAccountSourceKind Source, int? SourceId)[] movements
    )
    {
        await using var db = fixture.CreateContext(shop.Owner);
        var account = await db.CurrentAccounts.SingleOrDefaultAsync(a => a.CustomerId == shop.CustomerId);
        if (account is null)
        {
            account = CurrentAccount.Open(shop.CustomerId);
            account.TenantId = shop.Owner.TenantId!.Value;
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
            entry.TenantId = shop.Owner.TenantId!.Value;
            db.CurrentAccountEntries.Add(entry);
        }

        await db.SaveChangesAsync();
    }

    private async Task<IReadOnlyCollection<CurrentAccountEntryDto>> LedgerAsync(
        Shop shop,
        FakeCurrentUser? asUser = null
    )
    {
        var user = asUser ?? shop.Owner;
        await using var db = fixture.CreateContext(user);
        var page = await new GetCurrentAccountEntriesQueryHandler(db, new SaleInvoiceBadges(db, user)).Handle(
            new GetCurrentAccountEntriesQuery { CustomerId = shop.CustomerId },
            CancellationToken.None
        );
        return page.Value.Items;
    }

    [RequiresDockerFact]
    public async Task ASaleOnAccount_CarriesItsInvoiceOntoTheCustomersLedger_AndACollectionCarriesNone()
    {
        var shop = await ShopAsync();
        var fisId = await SoldAsync(shop);

        // The fiş's own veresiye, the correction a cancellation would write beside it, and a collection typed by hand.
        await OnTheLedgerAsync(
            shop,
            (CurrentAccountEntryType.Sale, CurrentAccountSourceKind.SaleDocument, fisId),
            (CurrentAccountEntryType.Adjustment, CurrentAccountSourceKind.SaleDocument, fisId),
            (CurrentAccountEntryType.Collection, CurrentAccountSourceKind.Manual, null)
        );

        var entries = await LedgerAsync(shop);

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
        var shop = await ShopAsync();
        var officer = await StockOfficerAsync(shop, assignedTo: shop.DrawerId);
        var theirs = await SoldAsync(shop, "2026-00001");
        var anothers = await SoldAsync(shop, "2026-00002", drawerId: shop.OtherDrawerId);
        var invoiced = await SoldAsync(shop, "2026-00003", drawerId: shop.OtherDrawerId);
        Assert.True((await IssueAsync(shop, invoiced)).IsSuccess);

        // The ledger is the customer's, not a drawer's: all three debts are on it, whoever reads it.
        await OnTheLedgerAsync(
            shop,
            (CurrentAccountEntryType.Sale, CurrentAccountSourceKind.SaleDocument, theirs),
            (CurrentAccountEntryType.Sale, CurrentAccountSourceKind.SaleDocument, anothers),
            (CurrentAccountEntryType.Sale, CurrentAccountSourceKind.SaleDocument, invoiced)
        );

        var read = (await LedgerAsync(shop, officer)).ToDictionary(e => e.SourceId!.Value, e => e.Invoice);

        Assert.Equal(new SaleInvoiceBadgeDto(null, InvoicingMode.Simulation, null, CanIssue: true), read[theirs]);
        // Neither offered, nor told of an invoice whose every endpoint would refuse them.
        Assert.Null(read[anothers]);
        Assert.Null(read[invoiced]);
        // The owner reads every drawer, and is told of all three.
        Assert.All((await LedgerAsync(shop)).Select(e => e.Invoice), Assert.NotNull);
    }
}
