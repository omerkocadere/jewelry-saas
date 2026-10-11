using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Application.Sales.CompleteSale;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Counterparties;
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
    private sealed record Shop(int KasaId, int DepoId, int BankId, int RingId, int OwnerId, int WorkshopId);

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
        var shop = await SeedAsync();

        try
        {
            var documentId = await CompleteAsync(shop);

            await using var db = fixture.CreateContext();

            var transactions = await db
                .VaultTransactions.AsNoTracking()
                .Include(t => t.Movements)
                .OrderBy(t => t.VaultId)
                .ToListAsync();

            // Exactly two: none on Depo, and nothing hand-typed or left over.
            Assert.Equal([shop.KasaId, shop.BankId], transactions.Select(t => t.VaultId).Order());
            Assert.All(
                transactions,
                t =>
                {
                    Assert.Equal((VaultSourceKind.SaleDocument, (int?)documentId), (t.SourceKind, t.SourceId));
                    Assert.Equal(RungAt, t.OccurredAt);
                }
            );

            // Kasa's has no line — the fiş moved nothing there; the bank's has the card.
            Assert.Empty(transactions.Single(t => t.VaultId == shop.KasaId).Movements);
            var card = Assert.Single(transactions.Single(t => t.VaultId == shop.BankId).Movements);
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
            await using var other = new ApplicationDbContext(options, user);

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
        var shop = await SeedAsync();

        try
        {
            var connectionString = fixture.ConnectionString;
            var racer = new OpensTheFisTransactionFirst(connectionString);

            var result = await TryCompleteAsync(shop, racer);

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

    private async Task<int> CompleteAsync(Shop shop)
    {
        var result = await TryCompleteAsync(shop);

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
        var shop = await SeedAsync();

        try
        {
            var seller = new FakeCurrentUser { Role = AppRoles.StoreStaff, UserId = shop.OwnerId };

            var refused = await TryCompleteAsync(shop, asUser: seller, counterpartyId: shop.WorkshopId);

            Assert.Equal(CounterpartyErrors.NotFound(shop.WorkshopId).Code, refused.Error.Code);

            await using (var db = fixture.CreateContext())
                Assert.False(await db.SaleDocuments.AnyAsync());

            // The same seller, the same basket, and nobody's name on it: an ordinary sale.
            var anonymous = await TryCompleteAsync(shop, asUser: seller);
            Assert.True(anonymous.IsSuccess, anonymous.IsFailure ? anonymous.Error.Code : null);
        }
        finally
        {
            await ClearAsync();
        }

        shop = await SeedAsync();

        try
        {
            var owners = await TryCompleteAsync(shop, counterpartyId: shop.WorkshopId);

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
        var shop = await SeedAsync();

        try
        {
            var seller = new FakeCurrentUser { Role = AppRoles.StoreStaff, UserId = shop.OwnerId };

            foreach (var price in new[] { 5_000m, 12_000m })
            {
                var probed = await TryCompleteAsync(shop, asUser: seller, price: price, paid: false, acceptLoss: false);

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
        var shop = await SeedAsync();

        try
        {
            var refused = await TryCompleteAsync(shop, price: 0m, paid: false, gramRate: null);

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
        Shop shop,
        IInterceptor? racer = null,
        FakeCurrentUser? asUser = null,
        int? counterpartyId = null,
        decimal price = 12_000m,
        bool paid = true,
        decimal? gramRate = 7_000m,
        bool acceptLoss = true
    )
    {
        var user = asUser ?? new FakeCurrentUser { UserId = shop.OwnerId };
        List<IInterceptor> interceptors = [new TenantEntityInterceptor(user)];
        if (racer is not null)
            interceptors.Add(racer);

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(fixture.ConnectionString)
            .AddInterceptors(interceptors)
            .Options;
        await using var db = new ApplicationDbContext(options, user);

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
            new Valuer(RateSheets.Fresh(db, user), catalog, rates),
            new FixedTimeProvider(RungAt.AddHours(1)),
            NullLogger<CompleteSaleDocumentCommandHandler>.Instance
        );

        return await handler.Handle(
            new CompleteSaleDocumentCommand(
                shop.KasaId,
                CounterpartyId: counterpartyId,
                DisplayCurrency.TRY,
                CurrentAccountUnit: null,
                OccurredAt: RungAt,
                Notes: null,
                Items: [new SaleItemInput(shop.RingId, null, null, null, null, 1m, PriceBasis.PerUnit, price, null)],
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
                        SettlementVaultId: shop.BankId,
                        Description: null
                    ),
                ]
                : [],
                RateLockId: Guid.NewGuid(),
                AcceptLoss: acceptLoss
            ),
            CancellationToken.None
        );
    }

    /// <summary>One store, two drawers, a bank account, a ring on the shelf, and an account to sell it.</summary>
    private async Task<Shop> SeedAsync()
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

        return new Shop(kasa.Id, depo.Id, bank.Id, ring.Id, owner.UserId.Value, workshop.Id);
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
