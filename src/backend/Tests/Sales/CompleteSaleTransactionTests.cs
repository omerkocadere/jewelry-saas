using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Compliance.Identification;
using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Application.Sales.CompleteSale;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Data.Interceptors;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using AppRoles = KuyumSmart.Domain.Common.Roles;

namespace KuyumSmart.Tests.Sales;

/// <summary>
/// A completed fiş is a transaction on the drawer it was rung on — whatever moved there — and on every
/// account a tender of it settled into, and nowhere else.
/// </summary>
/// <remarks>
/// <para>The fiş: a 14-ayar ring off Kasa's shelf, paid wholly by a ₺12.000 card that settles at
/// Garanti POS. Nothing moves in Kasa — the ring was never in a drawer and the money lands at the bank —
/// and Kasa's history must still list the sale it was rung up on. Depo, the store's other drawer, is
/// untouched and must list nothing.</para>
///
/// <para>Through the real handler against a real server, because the headers are rows the handler
/// writes in its own transaction, beside the document whose id they carry — and because a second writer
/// opening the same header first is a race only a real unique index can lose.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class CompleteSaleTransactionTests(SqlServerFixture fixture)
{
    /// <summary><see cref="FakeCurrentUser"/>'s tenant, stamped by hand on every row seeded below.</summary>
    private const int Tenant = 1;

    private static readonly DateTimeOffset RungAt = new(2026, 9, 16, 12, 0, 0, TimeSpan.Zero);

    /// <param name="OwnerId">
    /// A real account: the sold piece records who sold it, through a foreign key. Assigned to Kasa as
    /// well, so the same account can ring the fiş as a seller.
    /// </param>
    /// <param name="WorkshopId">A supplier's card, with its account — a card a seller may not see.</param>
    private sealed record Seeded(int KasaId, int DepoId, int BankId, int RingId, int OwnerId, int WorkshopId);

    /// <summary>Prices nothing: the question here is where the fiş is written, not what it earned.</summary>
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

    [RequiresDockerFact]
    public async Task AFisPaidWhollyByCard_IsATransactionOnItsDrawer_AndAtTheBank_AndNowhereElse()
    {
        var tenant = await SeedAsync();

        try
        {
            var documentId = await CompleteAsync(tenant);

            await using var db = fixture.CreateContext();

            var transactions = await db
                .VaultTransactions.AsNoTracking()
                .Include(t => t.Movements)
                .OrderBy(t => t.VaultId)
                .ToListAsync();

            // Exactly two: none on Depo, and nothing hand-typed or left over.
            Assert.Equal([tenant.KasaId, tenant.BankId], transactions.Select(t => t.VaultId).Order());
            Assert.All(
                transactions,
                t =>
                {
                    Assert.Equal((VaultSourceKind.SaleDocument, (int?)documentId), (t.SourceKind, t.SourceId));
                    Assert.Equal(RungAt, t.OccurredAt);
                }
            );

            // Kasa's has no line — the fiş moved nothing there; the bank's has the card.
            Assert.Empty(transactions.Single(t => t.VaultId == tenant.KasaId).Movements);
            var card = Assert.Single(transactions.Single(t => t.VaultId == tenant.BankId).Movements);
            Assert.Equal((VaultMovementType.SaleTender, 12_000m), (card.MovementType, card.Quantity));
        }
        finally
        {
            await ClearAsync();
        }
    }

    /// <summary>
    /// Another writer opening the fiş's transaction on its drawer from its own connection, at the moment
    /// the handler saves the lines — after the handler looked for one and found none.
    /// </summary>
    private sealed class OpensTheFisTransactionFirst(string connectionString) : SaveChangesInterceptor
    {
        public bool Raced { get; private set; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            var mine = eventData
                .Context!.ChangeTracker.Entries<VaultTransaction>()
                .Where(e => e.State == EntityState.Added)
                .Select(e => e.Entity)
                .FirstOrDefault(t => t.SourceKind == VaultSourceKind.SaleDocument);

            if (mine is null || Raced)
                return result;

            Raced = true;

            var user = new FakeCurrentUser();
            var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connectionString).Options;
            await using var other = new ApplicationDbContext(options, TestDataScope.Of(user));

            var theirs = VaultTransaction.Open(mine.VaultId, mine.SourceKind, mine.SourceId, mine.OccurredAt);
            theirs.TenantId = Tenant;
            other.VaultTransactions.Add(theirs);
            await other.SaveChangesAsync(cancellationToken);

            return result;
        }
    }

    [RequiresDockerFact]
    public async Task AFisWhoseTransactionAnotherWriterOpenedFirst_GetsTheRetryableConflict()
    {
        var tenant = await SeedAsync();

        try
        {
            var connectionString = fixture.ConnectionString;
            var racer = new OpensTheFisTransactionFirst(connectionString);

            var result = await TryCompleteAsync(tenant, racer);

            Assert.True(racer.Raced);
            Assert.True(result.IsFailure);
            Assert.Equal(VaultErrors.BalanceChanged, result.Error);

            // The whole fiş rolled back; only the other writer's transaction is there.
            await using var db = fixture.CreateContext();
            Assert.False(await db.SaleDocuments.AnyAsync());
            Assert.False(await db.VaultMovements.AnyAsync());
            Assert.Equal(1, await db.VaultTransactions.CountAsync());
        }
        finally
        {
            await ClearAsync();
        }
    }

    /// <summary>
    /// The phone lost the response to a fiş the server had already written, and the seller tapped again:
    /// the same basket, under the same rate lock. It is one sale — answered with the fiş already written,
    /// not with a second one, and not with "this ring is already sold".
    /// </summary>
    [RequiresDockerFact]
    public async Task TheSameBasketSentTwice_IsOneFis_AndBothAnswersNameIt()
    {
        var tenant = await SeedAsync();

        try
        {
            var basket = Guid.NewGuid();

            var first = await TryCompleteAsync(tenant, rateLockId: basket);
            var again = await TryCompleteAsync(tenant, rateLockId: basket);

            Assert.True(first.IsSuccess, first.IsFailure ? first.Error.Code : null);
            Assert.True(again.IsSuccess, again.IsFailure ? again.Error.Code : null);
            Assert.Equal(first.Value, again.Value);

            await using var db = fixture.CreateContext();
            var fis = Assert.Single(await db.SaleDocuments.AsNoTracking().ToListAsync());
            Assert.Equal(basket, fis.RateLockId);

            // The card landed at the bank once.
            Assert.Equal(1, await db.VaultMovements.CountAsync());
        }
        finally
        {
            await ClearAsync();
        }
    }

    /// <summary>
    /// Another copy of the same request writing its fiş from its own connection, at the moment the handler
    /// saves its own — after the handler looked under the lock and found nothing.
    /// </summary>
    private sealed class WritesTheSameBasketFirst(string connectionString) : SaveChangesInterceptor
    {
        public int? TheirFisId { get; private set; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            var mine = eventData
                .Context!.ChangeTracker.Entries<SaleDocument>()
                .FirstOrDefault(e => e.State == EntityState.Added)
                ?.Entity;

            if (mine is null || TheirFisId is not null)
                return result;

            var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connectionString).Options;
            await using var other = new ApplicationDbContext(options, TestDataScope.Of(new FakeCurrentUser()));

            var theirs = SaleDocument.Complete(
                "RACE-0001",
                mine.StoreId,
                mine.VaultId,
                counterpartyId: null,
                DisplayCurrency.TRY,
                SaleKind.Gold,
                items: [],
                tenders: [],
                LedgerResidual.InMoney(SettlementUnit.TRY, 0m),
                new SaleSeal(7_000m, null, null, 0m),
                new SaleDocumentContext(mine.OccurredAt, null, "Ayşe"),
                IdentificationStamps.Small,
                rateLockId: mine.RateLockId
            );
            theirs.TenantId = Tenant;
            other.SaleDocuments.Add(theirs);
            await other.SaveChangesAsync(cancellationToken);

            TheirFisId = theirs.Id;
            return result;
        }
    }

    /// <summary>
    /// Two copies of one basket overlapped and both passed the lookup. The index lets one fiş through, and
    /// the copy it refused answers with that fiş — not with a 500 for a sale that went through.
    /// </summary>
    [RequiresDockerFact]
    public async Task TwoCopiesOfABasketOverlapping_WriteOneFis_AndBothAnswerWithIt()
    {
        var tenant = await SeedAsync();

        try
        {
            var racer = new WritesTheSameBasketFirst(fixture.ConnectionString);

            var result = await TryCompleteAsync(tenant, racer);

            Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
            Assert.Equal(racer.TheirFisId, result.Value);

            // This copy rolled back whole: the other fiş alone, nothing moved, the ring still on the shelf.
            await using var db = fixture.CreateContext();
            Assert.Equal(racer.TheirFisId, (await db.SaleDocuments.SingleAsync()).Id);
            Assert.False(await db.VaultMovements.AnyAsync());
            Assert.Equal(ProductState.Active, (await db.Products.SingleAsync(p => p.Id == tenant.RingId)).State);
        }
        finally
        {
            await ClearAsync();
        }
    }

    /// <summary>
    /// A row is one physical piece. Two writers that both read the ring Active cannot both write it: the
    /// sale lands, and an edit saved after it — which would write Active back over Sold — is refused.
    /// </summary>
    [RequiresDockerFact]
    public async Task AnEditSavedAfterThePieceWasSold_IsRefused()
    {
        var tenant = await SeedAsync();

        try
        {
            await using var till = fixture.CreateContext();
            await using var editor = fixture.CreateContext();
            var sold = await till.Products.SingleAsync(p => p.Id == tenant.RingId);
            var edited = await editor.Products.SingleAsync(p => p.Id == tenant.RingId);

            sold.State = ProductState.Sold;
            await till.SaveChangesAsync();

            edited.ProductName = "Tek taş";
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => editor.SaveChangesAsync());
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task AFisWithACustomer_IsScreened_BeforeAnythingIsWritten()
    {
        var tenant = await SeedAsync();

        try
        {
            var screening = FakeScreening.Passing();

            var result = await TryCompleteAsync(tenant, counterpartyId: tenant.WorkshopId, screening: screening);

            Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
            Assert.Equal([(tenant.WorkshopId, ScreeningTrigger.SaleCompletion)], screening.Calls);
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task AHeldCustomer_GetsApprovalRequired_AndNoFisIsWritten()
    {
        var tenant = await SeedAsync();

        try
        {
            var result = await TryCompleteAsync(
                tenant,
                counterpartyId: tenant.WorkshopId,
                screening: FakeScreening.Holding()
            );

            Assert.Equal(ComplianceErrors.ApprovalRequired, result.Error);
            await using var db = fixture.CreateContext();
            Assert.False(await db.SaleDocuments.AnyAsync());
            Assert.False(await db.VaultTransactions.AnyAsync());
            Assert.Equal(ProductState.Active, (await db.Products.SingleAsync(p => p.Id == tenant.RingId)).State);
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task AFisWithoutACustomer_IsNotScreened()
    {
        var tenant = await SeedAsync();

        try
        {
            var screening = FakeScreening.Holding();

            var result = await TryCompleteAsync(tenant, screening: screening);

            Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
            Assert.Empty(screening.Calls);
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task AFisAlreadyWrittenUnderItsLock_IsAnsweredWithoutScreening()
    {
        var tenant = await SeedAsync();

        try
        {
            var basket = Guid.NewGuid();
            var first = await TryCompleteAsync(
                tenant,
                counterpartyId: tenant.WorkshopId,
                rateLockId: basket,
                screening: FakeScreening.Passing()
            );
            Assert.True(first.IsSuccess, first.IsFailure ? first.Error.Code : null);

            // The same request sent again — the card matching the list in between must not turn it into a refusal.
            var holding = FakeScreening.Holding();
            var again = await TryCompleteAsync(
                tenant,
                counterpartyId: tenant.WorkshopId,
                rateLockId: basket,
                screening: holding
            );

            Assert.True(again.IsSuccess, again.IsFailure ? again.Error.Code : null);
            Assert.Equal(first.Value, again.Value);
            Assert.Empty(holding.Calls);
        }
        finally
        {
            await ClearAsync();
        }
    }

    private async Task<int> CompleteAsync(Seeded tenant)
    {
        var result = await TryCompleteAsync(tenant);

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        return result.Value;
    }

    /// <summary>
    /// A seller cannot ring a fiş to a supplier's card by sending its id: to them the card is not
    /// there, on this door as on every other (<c>CounterpartyAccess</c>). The owner, who can see it, can —
    /// which is how a workshop is paid in metal.
    /// </summary>
    [RequiresDockerFact]
    public async Task ASeller_CannotRingAFisToASuppliersCard_AndTheOwnerCan()
    {
        var tenant = await SeedAsync();

        try
        {
            var seller = new FakeCurrentUser { Role = AppRoles.StoreStaff, UserId = tenant.OwnerId };

            // Asked before the card is screened or judged for identification: a holding screening is never reached, so
            // a supplier's id answers exactly as an id that does not exist.
            var screening = FakeScreening.Holding();
            var refused = await TryCompleteAsync(
                tenant,
                asUser: seller,
                counterpartyId: tenant.WorkshopId,
                screening: screening
            );

            Assert.Equal(CounterpartyErrors.NotFound(tenant.WorkshopId).Code, refused.Error.Code);
            Assert.Empty(screening.Calls);

            await using (var db = fixture.CreateContext())
                Assert.False(await db.SaleDocuments.AnyAsync());

            // The same seller, the same basket, and nobody's name on it: an ordinary sale.
            var anonymous = await TryCompleteAsync(tenant, asUser: seller);
            Assert.True(anonymous.IsSuccess, anonymous.IsFailure ? anonymous.Error.Code : null);
        }
        finally
        {
            await ClearAsync();
        }

        tenant = await SeedAsync();

        try
        {
            var owners = await TryCompleteAsync(tenant, counterpartyId: tenant.WorkshopId);

            Assert.True(owners.IsSuccess, owners.IsFailure ? owners.Error.Code : null);
        }
        finally
        {
            await ClearAsync();
        }
    }

    /// <summary>
    /// The price is judged last, after every refusal that does not depend on what the ring cost. A seller
    /// probing with nobody's name on an unpaid fiş gets the same answer below cost (₺5.000) as at it
    /// (₺12.000) — "a customer is needed for credit" — so the answer cannot be used to find the cost
    /// without selling the ring. Nothing is written either way.
    /// </summary>
    [RequiresDockerFact]
    public async Task APriceProbe_MeetsTheFissOwnRefusalFirst_WhateverTheRingCost()
    {
        var tenant = await SeedAsync();

        try
        {
            var seller = new FakeCurrentUser { Role = AppRoles.StoreStaff, UserId = tenant.OwnerId };

            foreach (var price in new[] { 5_000m, 12_000m })
            {
                var probed = await TryCompleteAsync(
                    tenant,
                    asUser: seller,
                    price: price,
                    paid: false,
                    acceptLoss: false
                );

                Assert.Equal(SaleErrors.CounterpartyRequiredForCredit.Code, probed.Error.Code);
            }

            await using var db = fixture.CreateContext();
            Assert.False(await db.SaleDocuments.AnyAsync());
            Assert.False(await db.SaleDocumentCounters.AnyAsync());
        }
        finally
        {
            await ClearAsync();
        }
    }

    /// <summary>
    /// With the feed silent the ring has no label and no cost to judge a price against — and still it
    /// does not go for ₺0,00, for the owner or anyone: a zero there is a box nobody typed in.
    /// </summary>
    [RequiresDockerFact]
    public async Task AnUnlabelledPiece_IsNotRungAtNothing()
    {
        var tenant = await SeedAsync();

        try
        {
            var refused = await TryCompleteAsync(tenant, price: 0m, paid: false, gramRate: null);

            Assert.Equal("Sale.Price.UnlabelledPieceAtZero", refused.Error.Code);

            await using var db = fixture.CreateContext();
            Assert.False(await db.SaleDocuments.AnyAsync());
        }
        finally
        {
            await ClearAsync();
        }
    }

    /// <param name="price">What the ring is rung at.</param>
    /// <param name="paid">Whether a card pays the price in full; unpaid, the fiş leaves it all on account.</param>
    /// <param name="gramRate">The feed's has gram rate; <c>null</c> is a silent feed, so the ring has no label.</param>
    private async Task<Result<int>> TryCompleteAsync(
        Seeded tenant,
        IInterceptor? racer = null,
        FakeCurrentUser? asUser = null,
        int? counterpartyId = null,
        Guid? rateLockId = null,
        decimal price = 12_000m,
        bool paid = true,
        decimal? gramRate = 7_000m,
        bool acceptLoss = true,
        FakeScreening? screening = null
    )
    {
        var user = asUser ?? new FakeCurrentUser { UserId = tenant.OwnerId };
        List<IInterceptor> interceptors = [new TenantEntityInterceptor(TestDataScope.Of(user))];
        if (racer is not null)
            interceptors.Add(racer);

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(fixture.ConnectionString)
            .AddInterceptors(interceptors)
            .Options;
        await using var db = new ApplicationDbContext(options, TestDataScope.Of(user));

        var feed = new StubExchangeRateService(gramRate: gramRate, silverGramRate: 60m);
        var rates = new FineGramRates(feed);
        var catalog = StubGoldCoinCatalog.Empty;

        var handler = new CompleteSaleDocumentCommandHandler(
            db,
            user,
            new NoQuotes(),
            catalog,
            feed,
            new VaultPosting(db),
            rates,
            new Valuer(RateSheets.Fresh(db), catalog, rates),
            new FixedTimeProvider(RungAt.AddHours(1)),
            screening ?? FakeScreening.Passing(),
            new LiraValuation(feed),
            IdentificationGates.For(db, new FixedTimeProvider(RungAt.AddHours(1))),
            NullLogger<CompleteSaleDocumentCommandHandler>.Instance
        );

        return await handler.Handle(
            new CompleteSaleDocumentCommand(
                tenant.KasaId,
                CounterpartyId: counterpartyId,
                DisplayCurrency.TRY,
                CurrentAccountUnit: null,
                OccurredAt: RungAt,
                Notes: null,
                Items: [new SaleItemInput(tenant.RingId, null, null, null, null, 1m, PriceBasis.PerUnit, price, null)],
                Tenders: paid
                    ?
                    [
                        new SaleTenderInput(
                            TenderKind.CreditCard,
                            SettlementUnit.TRY,
                            Purity: null,
                            GoldCoinId: null,
                            Quantity: price,
                            PriceBasis.PerUnit,
                            Price: 1m,
                            new SaleTenderCardInput(Instalments: 1, CommissionRate: 0m, CommissionBearer.Store),
                            SettlementVaultId: tenant.BankId,
                            Description: null
                        ),
                    ]
                    : [],
                RateLockId: rateLockId ?? Guid.NewGuid(),
                AcceptLoss: acceptLoss
            ),
            CancellationToken.None
        );
    }

    /// <summary>One store, two drawers, a bank account, a ring on the shelf, and an account to sell it.</summary>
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
        var depo = Vault.OpenDrawer("Depo", store.Id);
        var bank = Vault.OpenBankAccount("Garanti POS", SettlementUnit.TRY);
        foreach (var vault in new[] { kasa, depo, bank })
            vault.TenantId = Tenant;
        kasa.AssignedUsers.Add(new VaultUser { UserId = owner.UserId!.Value });
        db.Vaults.AddRange(kasa, depo, bank);

        var workshop = new Counterparty
        {
            TenantId = Tenant,
            FullName = "Ahmet Atölye",
            Type = CounterpartyType.Corporate,
            Role = CounterpartyRole.Workshop,
        };
        db.Counterparties.Add(workshop);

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

        var account = CurrentAccount.Open(workshop.Id);
        account.TenantId = Tenant;
        db.CurrentAccounts.Add(account);
        await db.SaveChangesAsync();

        return new Seeded(kasa.Id, depo.Id, bank.Id, ring.Id, owner.UserId.Value, workshop.Id);
    }

    /// <summary>
    /// What this class writes that holds a drawer or a piece in place — before the test and after it.
    /// </summary>
    private async Task ClearAsync()
    {
        await using var db = fixture.CreateContext();

        await db.VaultMovements.ExecuteDeleteAsync();
        await db.VaultTransactions.ExecuteDeleteAsync();
        await db.SaleDocuments.ExecuteDeleteAsync();
        await db.SaleDocumentCounters.ExecuteDeleteAsync();
        await db.CurrentAccountEntries.ExecuteDeleteAsync();
        await db.CurrentAccounts.ExecuteDeleteAsync();
    }
}
