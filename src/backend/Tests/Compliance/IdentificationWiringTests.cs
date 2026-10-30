using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Compliance.Identification;
using KuyumSmart.Application.CurrentAccounts.PostEntry;
using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Application.Sales.CompleteSale;
using KuyumSmart.Application.Sales.GetSaleById;
using KuyumSmart.Application.Sales.Invoicing.Common;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Application.Vaults.RecordMovement;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using AppRoles = KuyumSmart.Domain.Common.Roles;

namespace KuyumSmart.Tests.Compliance;

/// <summary>
/// Identification where it is asked for — a fiş and a hand-posted collection or payment — through the real handlers
/// against a real server: nothing is written until the customer's identity is in, the verification is spent by the
/// transaction that used it, and a refused attempt does not spend it.
/// </summary>
/// <remarks>The same tenant as <c>CompleteSaleTransactionTests</c>'s, trimmed to what these questions need; every row
/// is removed again, since a card cannot be deleted from under an identification that points at it.</remarks>
[Collection(SqlServerCollection.Name)]
public class IdentificationWiringTests(SqlServerFixture fixture) : IAsyncLifetime
{
    private const int Tenant = 1;

    private static readonly DateTimeOffset RungAt = new(2026, 9, 16, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = RungAt.AddHours(1);

    private sealed record Seeded(int KasaId, int BankId, int RingId, int OwnerId, int CustomerId, int WholesalerId);

    public Task InitializeAsync() => ClearAsync();

    public Task DisposeAsync() => ClearAsync();

    /// <summary>Prices nothing: the question here is what a fiş needs before it is written, not what it earned.</summary>
    private sealed class NoQuotes : IValuationService
    {
        public Task<Result<ValuationResult>> ValueAsync(
            ValuableRef asset,
            decimal quantity,
            ValuationSide side,
            DisplayCurrency currency,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(Result.Success(ValuationResult.Unquoted()));

        public Task<decimal?> QuotePureGoldAsync(
            ValuationSide side,
            DisplayCurrency currency,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException("A fiş never quotes the has line.");
    }

    private async Task<Seeded> SeedAsync()
    {
        await ClearAsync();

        await using var db = fixture.CreateContext();

        await db.VaultBalances.ExecuteDeleteAsync();
        await db.Products.ExecuteDeleteAsync();
        await db.Counterparties.ExecuteDeleteAsync();
        await db.Vaults.ExecuteDeleteAsync();
        await db.Categories.ExecuteDeleteAsync();
        await db.PriceScreens.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.Stores.ExecuteDeleteAsync();

        if (!await db.Tenants.AnyAsync())
        {
            db.Tenants.Add(new Tenant { Name = "Goldman" });
            await db.SaveChangesAsync();
        }

        var owner = await CounterSeller.EnsureAsync(db);

        var store = new Store { TenantId = Tenant, Name = "Avcılar" };
        var category = new Category { Code = "YZK", Name = "Yüzük" };
        db.Stores.Add(store);
        db.Categories.Add(category);
        await db.SaveChangesAsync();

        var kasa = Vault.OpenDrawer("Kasa", store.Id);
        var bank = Vault.OpenBankAccount("Garanti POS", SettlementUnit.TRY);
        foreach (var vault in new[] { kasa, bank })
            vault.TenantId = Tenant;
        kasa.AssignedUsers.Add(new VaultUser { UserId = owner.UserId!.Value });
        db.Vaults.AddRange(kasa, bank);

        var customer = new Counterparty
        {
            TenantId = Tenant,
            FullName = "Ahmet Müşteri",
            Type = CounterpartyType.Individual,
            Role = CounterpartyRole.Customer,
        };
        var wholesaler = new Counterparty
        {
            TenantId = Tenant,
            FullName = "Ali Toptancı",
            Type = CounterpartyType.Corporate,
            Role = CounterpartyRole.Wholesaler,
        };
        db.Counterparties.AddRange(customer, wholesaler);

        var ring = new Product
        {
            TenantId = Tenant,
            StoreId = store.Id,
            CategoryId = category.Id,
            Code = "YZK-0001",
            State = ProductState.Active,
            PricingMode = PricingMode.GramBased,
            MetalType = MetalType.Gold,
            Purity = Karat.Karat14,
            GrossWeight = 2.00m,
            NetWeight = 2.00m,
            Workmanship = 0.272m,
        };
        db.Products.Add(ring);
        await db.SaveChangesAsync();

        foreach (var card in new[] { customer, wholesaler })
        {
            var account = CurrentAccount.Open(card.Id);
            account.TenantId = Tenant;
            db.CurrentAccounts.Add(account);
        }

        await db.SaveChangesAsync();

        return new Seeded(kasa.Id, bank.Id, ring.Id, owner.UserId.Value, customer.Id, wholesaler.Id);
    }

    /// <summary>What this class writes that holds a drawer, a piece or a card in place — before a test and after it.</summary>
    private async Task ClearAsync()
    {
        await using var db = fixture.CreateContext();

        await db.VaultMovements.ExecuteDeleteAsync();
        await db.VaultTransactions.ExecuteDeleteAsync();
        await db.SaleDocuments.ExecuteDeleteAsync();
        await db.SaleDocumentCounters.ExecuteDeleteAsync();
        await db.CurrentAccountEntries.ExecuteDeleteAsync();
        await db.IdentityVerifications.ExecuteDeleteAsync();
        await db.CurrentAccounts.ExecuteDeleteAsync();
    }

    private async Task<int> VerificationAsync(Seeded tenant, int card)
    {
        await using var db = fixture.CreateContext();
        var verification = IdentityVerification.Record(
            Tenant,
            card,
            "{}",
            IdentificationMethod.HandwrittenForm,
            [0xFF, 0xD8, 0xFF],
            "image/jpeg",
            PrivacyNotice.Version,
            tenant.OwnerId,
            "Ayşe",
            RungAt.AddMinutes(50)
        );
        db.IdentityVerifications.Add(verification);
        await db.SaveChangesAsync();
        return verification.Id;
    }

    private static CompleteSaleDocumentCommandHandler HandlerFor(
        ApplicationDbContext db,
        FakeCurrentUser user,
        StubExchangeRateService feed
    )
    {
        var rates = new FineGramRates(feed);
        var catalog = StubGoldCoinCatalog.Empty;
        var clock = new FixedTimeProvider(Now);

        return new CompleteSaleDocumentCommandHandler(
            db,
            user,
            new NoQuotes(),
            catalog,
            feed,
            new VaultPosting(db),
            rates,
            new Valuer(RateSheets.Fresh(db), catalog, rates),
            clock,
            FakeScreening.Passing(),
            new LiraValuation(feed),
            IdentificationGates.For(db, clock),
            NullLogger<CompleteSaleDocumentCommandHandler>.Instance
        );
    }

    /// <summary>Cash into the drawer, by hand, the way the counter does it.</summary>
    private async Task DepositCashAsync(Seeded tenant, decimal amount)
    {
        var user = new FakeCurrentUser { UserId = tenant.OwnerId };
        await using var db = fixture.CreateContext(user);

        var deposited = await new RecordVaultMovementCommandHandler(
            db,
            user,
            StubGoldCoinCatalog.Empty,
            new VaultPosting(db),
            new FixedTimeProvider(Now)
        ).Handle(
            new RecordVaultMovementCommand(
                tenant.KasaId,
                VaultMovementType.Deposit,
                [new ValuableLineInput(ValuableKind.Cash, SettlementUnit.TRY, null, null, amount)],
                OccurredAt: RungAt,
                Description: null
            ),
            CancellationToken.None
        );
        Assert.True(deposited.IsSuccess, deposited.IsFailure ? deposited.Error.Code : null);
    }

    /// <summary>The ring at <paramref name="price"/>, paid by card — or, with <paramref name="giveCash"/>, a cash payout the empty drawer cannot cover.</summary>
    private async Task<Result<int>> CompleteAsync(
        Seeded tenant,
        int? counterpartyId,
        decimal price,
        int? verificationId = null,
        LinkedAnswer? answer = null,
        DisplayCurrency currency = DisplayCurrency.TRY,
        bool giveCash = false,
        IReadOnlyDictionary<CurrencyCode, (decimal Bid, decimal Ask)>? pairs = null,
        bool asSeller = false
    )
    {
        var user = new FakeCurrentUser { UserId = tenant.OwnerId };
        if (asSeller)
        {
            // A StoreStaff of the drawer's store: the supplier's card is not theirs to see.
            await using var lookup = fixture.CreateContext();
            var storeId = await lookup.Vaults.Where(v => v.Id == tenant.KasaId).Select(v => v.StoreId).SingleAsync();
            user = new FakeCurrentUser
            {
                UserId = tenant.OwnerId,
                Role = AppRoles.StoreStaff,
                StoreId = storeId,
            };
        }

        await using var db = fixture.CreateContext(user);

        var handler = HandlerFor(
            db,
            user,
            new StubExchangeRateService(gramRate: 7_000m, silverGramRate: 60m, pairs: pairs)
        );

        SaleItemInput item = giveCash
            ? new(null, ValuableKind.Cash, SettlementUnit.TRY, null, null, price, PriceBasis.PerUnit, 1m, null)
            : new(tenant.RingId, null, null, null, null, 1m, PriceBasis.PerUnit, price, null);

        return await handler.Handle(
            new CompleteSaleDocumentCommand(
                tenant.KasaId,
                CounterpartyId: counterpartyId,
                currency,
                CurrentAccountUnit: null,
                OccurredAt: RungAt,
                Notes: null,
                Items: [item],
                Tenders:
                [
                    new SaleTenderInput(
                        TenderKind.CreditCard,
                        currency.ToSettlementUnit(),
                        Purity: null,
                        GoldCoinId: null,
                        Quantity: price,
                        PriceBasis.PerUnit,
                        Price: 1m,
                        new SaleTenderCardInput(Instalments: 1, CommissionRate: 0m, CommissionBearer.Store),
                        SettlementVaultId: tenant.BankId,
                        Description: null
                    ),
                ],
                RateLockId: Guid.NewGuid(),
                AcceptLoss: true,
                IdentityVerificationId: verificationId,
                LinkedAnswer: answer
            ),
            CancellationToken.None
        );
    }

    private async Task<Result<int>> PostAsync(
        Seeded tenant,
        int card,
        CurrentAccountEntryType type,
        decimal amount,
        int? verificationId = null,
        LedgerDirection? direction = null,
        SettlementUnit unit = SettlementUnit.TRY,
        LinkedAnswer? answer = null,
        decimal? gramRate = 7_000m
    )
    {
        var user = new FakeCurrentUser { UserId = tenant.OwnerId };
        await using var db = fixture.CreateContext(user);
        var clock = new FixedTimeProvider(Now);

        return await new PostCurrentAccountEntryCommandHandler(
            db,
            user,
            new VaultPosting(db),
            clock,
            FakeScreening.Passing(),
            new LiraValuation(new StubExchangeRateService(gramRate: gramRate)),
            IdentificationGates.For(db, clock)
        ).Handle(
            new PostCurrentAccountEntryCommand(
                card,
                unit,
                amount,
                type,
                direction,
                OccurredAt: RungAt,
                VaultId: null,
                Description: null,
                IdentityVerificationId: verificationId,
                LinkedAnswer: answer
            ),
            CancellationToken.None
        );
    }

    [RequiresDockerFact]
    public async Task ALargeFis_WithoutAVerification_IsRefused_AndNothingIsWritten()
    {
        var tenant = await SeedAsync();

        var refused = await CompleteAsync(tenant, tenant.CustomerId, 400_000m);

        Assert.Equal("Identification.Required", refused.Error.Code);
        await using var db = fixture.CreateContext();
        Assert.False(await db.SaleDocuments.AnyAsync());
        Assert.False(await db.VaultMovements.AnyAsync());
    }

    [RequiresDockerFact]
    public async Task ALargeFis_WithAVerification_IsWritten_AndUsesItUp()
    {
        var tenant = await SeedAsync();
        var verificationId = await VerificationAsync(tenant, tenant.CustomerId);

        var written = await CompleteAsync(tenant, tenant.CustomerId, 400_000m, verificationId);

        Assert.True(written.IsSuccess, written.IsFailure ? written.Error.Code : null);
        await using var db = fixture.CreateContext();
        var fis = await db.SaleDocuments.SingleAsync(d => d.Id == written.Value);
        Assert.Equal(verificationId, fis.IdentityVerificationId);
        Assert.Equal(
            (400_000m, TransactionSide.Gave, 370_000m),
            (fis.IdentificationAmountTry, fis.IdentificationSide, fis.IdentificationThresholdTry)
        );
        Assert.Equal(
            written.Value,
            (await db.IdentityVerifications.SingleAsync(v => v.Id == verificationId)).SaleDocumentId
        );

        // The ring is sold, so the second fiş names cash instead — what matters is that it is turned away at the gate, before
        // the drawer is asked for anything.
        var again = await CompleteAsync(tenant, tenant.CustomerId, 400_000m, verificationId, giveCash: true);
        Assert.Equal("Identification.VerificationUnusable", again.Error.Code);
    }

    [RequiresDockerFact]
    public async Task ARefusedAttempt_DoesNotUseUpTheVerification()
    {
        var tenant = await SeedAsync();
        var verificationId = await VerificationAsync(tenant, tenant.CustomerId);

        // The fiş is judged and written, then the drawer cannot pay out the cash it names: the whole attempt is taken back.
        var refused = await CompleteAsync(tenant, tenant.CustomerId, 400_000m, verificationId, giveCash: true);

        Assert.True(refused.IsFailure);
        Assert.NotEqual("Identification.VerificationUnusable", refused.Error.Code);
        await using (var db = fixture.CreateContext())
        {
            Assert.False(await db.SaleDocuments.AnyAsync());
            Assert.Null((await db.IdentityVerifications.SingleAsync(v => v.Id == verificationId)).SaleDocumentId);
        }

        var corrected = await CompleteAsync(tenant, tenant.CustomerId, 400_000m, verificationId);
        Assert.True(corrected.IsSuccess, corrected.IsFailure ? corrected.Error.Code : null);
    }

    [RequiresDockerFact]
    public async Task TheFisDetail_SaysWhetherTheCustomerWasIdentified()
    {
        var tenant = await SeedAsync();
        var verificationId = await VerificationAsync(tenant, tenant.CustomerId);
        var identified = (await CompleteAsync(tenant, tenant.CustomerId, 400_000m, verificationId)).Value;

        var user = new FakeCurrentUser { UserId = tenant.OwnerId };
        await using var db = fixture.CreateContext(user);

        var detail = await new GetSaleByIdQueryHandler(db, user, new SaleInvoiceBadges(db, user)).Handle(
            new GetSaleByIdQuery(identified),
            CancellationToken.None
        );

        Assert.True(detail.IsSuccess, detail.IsFailure ? detail.Error.Code : null);
        Assert.True(detail.Value.IdentityVerified);
        Assert.Null(detail.Value.LinkedAnswer);
    }

    [RequiresDockerFact]
    public async Task ASmallFis_RecordsItsLiraValue()
    {
        var tenant = await SeedAsync();

        var written = await CompleteAsync(tenant, tenant.CustomerId, 50_000m);

        Assert.True(written.IsSuccess, written.IsFailure ? written.Error.Code : null);
        await using var db = fixture.CreateContext();
        var fis = await db.SaleDocuments.SingleAsync(d => d.Id == written.Value);
        Assert.Equal(50_000m, fis.IdentificationAmountTry);
        Assert.Null(fis.IdentityVerificationId);
    }

    [RequiresDockerFact]
    public async Task AScrapPurchaseSettledInCash_IsRecordedOnTheReceivedSide()
    {
        // 28 g of 22K scrap in (a tender, ~200.000 at the tenant's price) and 200.100 in cash out (an item line): by money the
        // tenant gave a little more, by the goods it bought. The side is the goods'.
        var tenant = await SeedAsync();
        await DepositCashAsync(tenant, 300_000m);
        var user = new FakeCurrentUser { UserId = tenant.OwnerId };
        await using (var db = fixture.CreateContext(user))
        {
            var handler = HandlerFor(db, user, new StubExchangeRateService(gramRate: 7_000m));
            var written = await handler.Handle(
                new CompleteSaleDocumentCommand(
                    tenant.KasaId,
                    CounterpartyId: tenant.CustomerId,
                    DisplayCurrency.TRY,
                    CurrentAccountUnit: null,
                    OccurredAt: RungAt,
                    Notes: null,
                    Items:
                    [
                        new SaleItemInput(
                            null,
                            ValuableKind.Cash,
                            SettlementUnit.TRY,
                            null,
                            null,
                            200_100m,
                            PriceBasis.PerUnit,
                            1m,
                            null
                        ),
                    ],
                    Tenders:
                    [
                        new SaleTenderInput(
                            TenderKind.Gold,
                            null,
                            Karat.Karat22,
                            null,
                            28m,
                            PriceBasis.PerUnit,
                            7_142.86m,
                            Card: null,
                            SettlementVaultId: null,
                            Description: null
                        ),
                    ],
                    RateLockId: Guid.NewGuid(),
                    AcceptLoss: true
                ),
                CancellationToken.None
            );

            Assert.True(written.IsSuccess, written.IsFailure ? written.Error.Code : null);
            await using var read = fixture.CreateContext();
            var fis = await read.SaleDocuments.SingleAsync(d => d.Id == written.Value);
            Assert.Equal((200_100m, TransactionSide.Received), (fis.IdentificationAmountTry, fis.IdentificationSide));
        }
    }

    [RequiresDockerFact]
    public async Task ALargeFisWithoutACustomer_IsRefused()
    {
        var tenant = await SeedAsync();

        var refused = await CompleteAsync(tenant, counterpartyId: null, 400_000m);

        Assert.Equal("Identification.CustomerRequired", refused.Error.Code);
    }

    [RequiresDockerFact]
    public async Task ALargeFisWithoutACustomer_GoesThrough_WhereMasakIsOff()
    {
        var tenant = await SeedAsync();

        // Tenant 1 is every class's on this container: the switch goes back as it was, whatever the outcome.
        await using var db = fixture.CreateContext();
        var settings = await db.TenantSettings.IgnoreQueryFilters().SingleOrDefaultAsync(s => s.TenantId == Tenant);
        var added = settings is null;
        settings ??= db.TenantSettings.Add(new TenantSettings { TenantId = Tenant }).Entity;
        var before = settings.ComplianceEnabled;
        settings.ComplianceEnabled = false;
        await db.SaveChangesAsync();
        try
        {
            var written = await CompleteAsync(tenant, counterpartyId: null, 400_000m);

            Assert.True(written.IsSuccess, written.IsFailure ? written.Error.Code : null);
        }
        finally
        {
            if (added)
                db.TenantSettings.Remove(settings);
            else
                settings.ComplianceEnabled = before;
            await db.SaveChangesAsync();
        }
    }

    [RequiresDockerFact]
    public async Task ADollarFis_WithoutAConversionRate_IsRefused()
    {
        var tenant = await SeedAsync();

        // A feed that quotes no dollar: the lira value cannot be worked out, and dollars are not guessed to be lira.
        var refused = await CompleteAsync(
            tenant,
            tenant.CustomerId,
            10_000m,
            currency: DisplayCurrency.USD,
            pairs: new Dictionary<CurrencyCode, (decimal Bid, decimal Ask)>()
        );

        Assert.Equal("Identification.RateUnavailable", refused.Error.Code);
        await using var db = fixture.CreateContext();
        Assert.False(await db.SaleDocuments.AnyAsync());
    }

    [RequiresDockerFact]
    public async Task ADollarFisToAWholesaler_DoesNotWaitOnADollarRate()
    {
        var tenant = await SeedAsync();

        var result = await CompleteAsync(
            tenant,
            tenant.WholesalerId,
            10_000m,
            currency: DisplayCurrency.USD,
            pairs: new Dictionary<CurrencyCode, (decimal Bid, decimal Ask)>()
        );

        // Whatever else it meets, it is not refused for want of a rate nobody asked for.
        Assert.NotEqual("Identification.RateUnavailable", result.IsFailure ? result.Error.Code : null);
    }

    [RequiresDockerFact]
    public async Task ALargeCollection_WithoutAVerification_IsRefused()
    {
        var tenant = await SeedAsync();

        var refused = await PostAsync(tenant, tenant.CustomerId, CurrentAccountEntryType.Collection, 400_000m);

        Assert.Equal("Identification.Required", refused.Error.Code);
        await using var db = fixture.CreateContext();
        Assert.False(await db.CurrentAccountEntries.AnyAsync());
    }

    [RequiresDockerFact]
    public async Task ALargeCollection_WithAVerification_IsPosted_AndStamped()
    {
        var tenant = await SeedAsync();
        var verificationId = await VerificationAsync(tenant, tenant.CustomerId);

        var posted = await PostAsync(
            tenant,
            tenant.CustomerId,
            CurrentAccountEntryType.Collection,
            400_000m,
            verificationId
        );

        Assert.True(posted.IsSuccess, posted.IsFailure ? posted.Error.Code : null);
        await using var db = fixture.CreateContext();
        var entry = await db.CurrentAccountEntries.SingleAsync(e => e.Id == posted.Value);
        Assert.Equal((400_000m, verificationId), (entry.IdentificationAmountTry, entry.IdentityVerificationId));
        Assert.Equal(
            posted.Value,
            (await db.IdentityVerifications.SingleAsync(v => v.Id == verificationId)).CurrentAccountEntryId
        );
    }

    [RequiresDockerFact]
    public async Task ALinkedCollection_CoversTheEarlierOnes_SoTheNextOneIsNotAskedAgain()
    {
        var tenant = await SeedAsync();
        Assert.True(
            (await PostAsync(tenant, tenant.CustomerId, CurrentAccountEntryType.Collection, 150_000m)).IsSuccess
        );
        Assert.True(
            (await PostAsync(tenant, tenant.CustomerId, CurrentAccountEntryType.Collection, 150_000m)).IsSuccess
        );

        var asked = await PostAsync(tenant, tenant.CustomerId, CurrentAccountEntryType.Collection, 100_000m);
        Assert.Equal("Identification.LinkedQuestion", asked.Error.Code);

        // "Linked", and the customer identified: the three belong together, and one identification covers all of them.
        var verificationId = await VerificationAsync(tenant, tenant.CustomerId);
        var linked = await PostAsync(
            tenant,
            tenant.CustomerId,
            CurrentAccountEntryType.Collection,
            100_000m,
            verificationId,
            answer: LinkedAnswer.Linked
        );
        Assert.True(linked.IsSuccess, linked.IsFailure ? linked.Error.Code : null);

        await using (var db = fixture.CreateContext())
        {
            Assert.All(
                await db.CurrentAccountEntries.Select(e => e.IdentityVerificationId).ToListAsync(),
                id => Assert.Equal(verificationId, id)
            );
        }

        // Another 100.000 a moment later: the earlier three are covered, so nothing adds up and nobody is asked again.
        var next = await PostAsync(tenant, tenant.CustomerId, CurrentAccountEntryType.Collection, 100_000m);
        Assert.True(next.IsSuccess, next.IsFailure ? next.Error.Code : null);
    }

    [RequiresDockerFact]
    public async Task ACorrection_IsNeverAskedForIdentity()
    {
        var tenant = await SeedAsync();

        var posted = await PostAsync(
            tenant,
            tenant.CustomerId,
            CurrentAccountEntryType.Adjustment,
            900_000m,
            direction: LedgerDirection.Debit
        );

        Assert.True(posted.IsSuccess, posted.IsFailure ? posted.Error.Code : null);
        await using var db = fixture.CreateContext();
        Assert.Null((await db.CurrentAccountEntries.SingleAsync(e => e.Id == posted.Value)).IdentificationAmountTry);
    }

    [RequiresDockerFact]
    public async Task APaymentToAWholesaler_IsNeverAskedForIdentity_AndRecordsItsValueWhenItIsKnown()
    {
        var tenant = await SeedAsync();

        // In grams, at a feed with a rate: the wholesaler is never asked, but a payment of 6,3 million lira is not recorded
        // as a payment of nothing.
        var posted = await PostAsync(
            tenant,
            tenant.WholesalerId,
            CurrentAccountEntryType.Payment,
            900m,
            unit: SettlementUnit.PureGoldGram
        );

        Assert.True(posted.IsSuccess, posted.IsFailure ? posted.Error.Code : null);
        await using var db = fixture.CreateContext();
        var entry = await db.CurrentAccountEntries.SingleAsync(e => e.Id == posted.Value);
        Assert.Null(entry.IdentityVerificationId);
        Assert.Equal(6_300_000m, entry.IdentificationAmountTry);
    }

    [RequiresDockerFact]
    public async Task APaymentToAWholesaler_InGrams_IsPosted_EvenWhenNoGramRateIsKnown()
    {
        var tenant = await SeedAsync();

        var posted = await PostAsync(
            tenant,
            tenant.WholesalerId,
            CurrentAccountEntryType.Payment,
            900m,
            unit: SettlementUnit.PureGoldGram,
            gramRate: null
        );

        // Valued when the tenant can, never refused for it: a supplier is not asked, so no rate is owed.
        Assert.True(posted.IsSuccess, posted.IsFailure ? posted.Error.Code : null);
        await using var db = fixture.CreateContext();
        Assert.Null((await db.CurrentAccountEntries.SingleAsync(e => e.Id == posted.Value)).IdentificationAmountTry);
    }

    [RequiresDockerFact]
    public async Task ASeller_CannotTellASuppliersCard_FromACardThatIsNotThere_AtTheThreshold()
    {
        var tenant = await SeedAsync();

        // Both are "not found" for a seller. The gate used to run first, so a card that is not there was asked for its
        // identity (409) while a supplier's was not found (404): the ids of supplier cards could be told apart.
        var forTheSupplier = await CompleteAsync(tenant, tenant.WholesalerId, 400_000m, asSeller: true);
        var forNobody = await CompleteAsync(tenant, 999_999, 400_000m, asSeller: true);

        Assert.True(forTheSupplier.IsFailure && forNobody.IsFailure);
        Assert.Equal(CounterpartyErrors.NotFound(tenant.WholesalerId).Code, forTheSupplier.Error.Code);
        Assert.Equal(forNobody.Error.Code, forTheSupplier.Error.Code);
    }
}
