using KuyumSmart.Application.Common.Behaviours;
using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Common.Models;
using KuyumSmart.Application.Compliance.Identification;
using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Application.Sales.CompleteSale;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Services.ExchangeRates;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Logging.Abstractions;
using AppRoles = KuyumSmart.Domain.Common.Roles;

namespace KuyumSmart.Tests.Sales;

/// <summary>
/// The rate a fiş is sealed at: the market's, whatever the tenant says its stock is worth that day.
/// </summary>
/// <remarks>
/// <para>The ring: 14 ayar, 2,00 gr, 272 milyem işçilik, no margin. <c>(0,272 + 0,585) × 2,00 = 1,714</c> has,
/// which at the feed's ₺7.000 is a label of exactly <b>₺11.998</b>.</para>
///
/// <para>Through the real handler against a real server, because the tenant's has fiyatı is a row and the
/// seal is a column: the question is which of the two rates reaches the document that gets written.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class CompleteSaleRateTests(SqlServerFixture fixture)
{
    /// <summary><see cref="FakeCurrentUser"/>'s tenant, stamped by hand on every row seeded below.</summary>
    private const int Tenant = 1;

    private const decimal FeedHasAltin = 7_000m;
    private const decimal RingHas = 1.714m;
    private const decimal RingLabel = 11_998m;

    private static readonly DateTimeOffset RungAt = new(2026, 10, 3, 10, 8, 0, TimeSpan.Zero);

    /// <param name="OwnerId">A real account: the sold piece records who sold it, through a foreign key.</param>
    /// <param name="StoreId">The branch a seller who is not an owner has to belong to, to work its drawer.</param>
    private sealed record Seeded(int KasaId, int RingId, int OwnerId, int StoreId);

    [RequiresDockerFact]
    public async Task OnADayTheTenantSetItsOwnHasFiyati_AFisIsStillSealedAtTheMarket()
    {
        var tenant = await SeedAsync(netWeight: 2.00m, workmanship: 0.272m);

        // Above the market on purpose. Sealed at this, the ring would cost 1,714 × 7.200 = ₺12.340,80 and
        // its own label — priced off the feed — would read as a sale at a loss.
        await SetTenantRateAsync(7_200m);

        try
        {
            var feed = new StubExchangeRateService(gramRate: FeedHasAltin, silverGramRate: 60m);

            // No AcceptLoss: a piece sold at its label is not a loss to confirm.
            var result = await CompleteAsync(tenant, _ => feed, RingLabel);

            Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);

            var fis = await ReadAsync(result.Value);

            Assert.Equal(FeedHasAltin, fis.PureGoldRate);
            Assert.Equal(PureGoldRateSource.Feed, fis.PureGoldRateSource);

            // The money counts at the rate the label was priced from, so a piece sold at its label with
            // no margin earns exactly nothing — not the gap between two rates.
            Assert.Equal(RingHas, Assert.Single(fis.Tenders).FineValue);
            Assert.Equal(0m, Assert.Single(fis.Profits).Amount);
        }
        finally
        {
            await SetTenantRateAsync(null);
            await ClearAsync();
        }
    }

    // ── The lock ──────────────────────────────────────────────────────────────
    //
    // Prod fiş 2026-00001: 14 ayar, 4,26 gr, 165 milyem işçilik, no margin — (0,165 + 0,585) × 4,26 = 3,195
    // has. Priced at 6.645,74 it read ₺21.233,14; by "tamamla" the feed said 6.647,03, the fiş was sealed
    // at that, and the cash counted for 3,194 has: a profit of −0,001 on a sale that earned nothing.

    private const decimal LockedRate = 6_645.74m;
    private const decimal MovedRate = 6_647.03m;

    /// <summary>The label at the locked rate: 3,195 × 6.645,74 = ₺21.233,1393, to the kuruş.</summary>
    private const decimal PricedAtTheLock = 21_233.14m;

    /// <summary>
    /// What outlives a request in the running app: the snapshot cache, the feed's version, the lock
    /// table and the clock that table expires by.
    /// </summary>
    private sealed class Server
    {
        public HybridCache Cache { get; } = LiveExchangeRates.NewCache();
        public RateFeed Feed { get; } = new();
        public ManualTimeProvider Clock { get; } = new(RungAt);
        public RateLocks Locks { get; }

        public Server() => Locks = new RateLocks(Clock);

        /// <summary>One request's rate service, over that request's own context.</summary>
        public IExchangeRateService RequestOn(ApplicationDbContext db) =>
            LiveExchangeRates.Service(db, RungAt, Cache, Feed, Locks);
    }

    [RequiresDockerFact]
    public async Task AFisIsSealedAtTheRateItsBasketWasPricedAt_HoweverTheFeedMovedSince()
    {
        var tenant = await SeedAsync(netWeight: 4.26m, workmanship: 0.165m);
        var server = new Server();

        try
        {
            var opened = await PriceTheBasketAsync(server);
            await FeedSaysAsync(server, MovedRate, RungAt.AddSeconds(-1));

            var result = await CompleteUnderLockAsync(tenant, server, opened.Id, PricedAtTheLock);

            // No AcceptLoss on the command: at the locked rate the label is the cost, to the kuruş.
            Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);

            var fis = await ReadAsync(result.Value);

            Assert.Equal(LockedRate, fis.PureGoldRate);
            Assert.Equal(PureGoldRateSource.Feed, fis.PureGoldRateSource);
            Assert.Equal(3.195m, Assert.Single(fis.Tenders).FineValue);
            Assert.Equal(0.000m, Assert.Single(fis.Profits).Amount);
        }
        finally
        {
            await ClearAsync();
        }
    }

    /// <summary>
    /// The same fiş with nothing pinned, which is what production did: sealed at the moved feed, the
    /// label sits under the new cost and the owner is asked to confirm a loss nobody made.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheSameFis_SealedAtTheMovedFeed_IsTheLossTheLockExistsToPrevent()
    {
        var tenant = await SeedAsync(netWeight: 4.26m, workmanship: 0.165m);
        var server = new Server();

        try
        {
            await PriceTheBasketAsync(server);
            await FeedSaysAsync(server, MovedRate, RungAt.AddSeconds(-1));

            var result = await CompleteAsync(tenant, server.RequestOn, PricedAtTheLock);

            Assert.True(result.IsFailure);
            Assert.Equal("Sale.Price.BelowCostNeedsConfirmation", result.Error.Code);
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task AFisWhoseLockIsUnknownOrHasExpired_IsRefused_AndNothingIsWritten()
    {
        var tenant = await SeedAsync(netWeight: 4.26m, workmanship: 0.165m);
        var server = new Server();

        try
        {
            var opened = await PriceTheBasketAsync(server);

            var unknown = await CompleteUnderLockAsync(tenant, server, Guid.NewGuid(), PricedAtTheLock);
            Assert.Equal(RateLockErrors.Expired, unknown.Error);

            server.Clock.Advance(TimeSpan.FromMinutes(new ExchangeRateOptions().RateLockMinutes));

            var expired = await CompleteUnderLockAsync(tenant, server, opened.Id, PricedAtTheLock);
            Assert.Equal(RateLockErrors.Expired, expired.Error);

            await using var db = fixture.CreateContext();
            Assert.False(await db.SaleDocuments.AnyAsync());
            Assert.False(await db.VaultMovements.AnyAsync());
        }
        finally
        {
            await ClearAsync();
        }
    }

    // ── A price at the label ──────────────────────────────────────────────────
    //
    // A 14 ayar piece of 4,00 gr with 0,035 işçilik and no margin: (0,035 + 0,585) × 4,00 = 2,480 has. At a
    // has rate of 6.573,13 its cost is ₺16.301,3624 and its label ₺16.301,36 — a kuruş figure that sits
    // under the cost by the 0,0024 the rounding dropped.

    private const decimal LabelRate = 6_573.13m;
    private const decimal LabelPrice = 16_301.36m;

    [RequiresDockerFact]
    public async Task APieceSoldAtItsLabel_WhoseLabelRoundedDown_IsNoLossToConfirm_AndEarnsNothing()
    {
        var tenant = await SeedAsync(netWeight: 4.00m, workmanship: 0.035m);
        var server = new Server();

        try
        {
            var opened = await PriceTheBasketAsync(server, LabelRate);

            var result = await CompleteUnderLockAsync(tenant, server, opened.Id, LabelPrice);

            // No AcceptLoss on the command.
            Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);

            var fis = await ReadAsync(result.Value);

            Assert.Equal(LabelRate, fis.PureGoldRate);
            Assert.Equal(2.480m, Assert.Single(fis.Tenders).FineValue);
            Assert.Equal(0.000m, Assert.Single(fis.Profits).Amount);
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task APieceSoldAtItsLabel_IsNotRefusedForStaffEither()
    {
        var tenant = await SeedAsync(netWeight: 4.00m, workmanship: 0.035m);
        var server = new Server();

        try
        {
            var opened = await PriceTheBasketAsync(server, LabelRate);

            var result = await CompleteUnderLockAsync(tenant, server, opened.Id, LabelPrice, AppRoles.StoreStaff);

            Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        }
        finally
        {
            await ClearAsync();
        }
    }

    /// <summary>
    /// Its opposite: the same seller and the same piece, a kuruş under the label. The label is the seller's
    /// own floor at no latitude, so the refusal quotes it back — it is not the owner's question about a
    /// loss, which staff are never asked, and not the silent refusal that would be naming the cost.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheSameSeller_AKurusUnderTheLabel_IsRefusedWithTheirOwnFloor_AndNothingIsWritten()
    {
        var tenant = await SeedAsync(netWeight: 4.00m, workmanship: 0.035m);
        var server = new Server();

        try
        {
            var opened = await PriceTheBasketAsync(server, LabelRate);

            var result = await CompleteUnderLockAsync(
                tenant,
                server,
                opened.Id,
                LabelPrice - 0.01m,
                AppRoles.StoreStaff
            );

            Assert.True(result.IsFailure);
            Assert.Equal("Sale.Price.BelowSellerFloor", result.Error.Code);
            Assert.Equal([LabelPrice, "TRY"], result.Error.MessageArgs);

            await using var db = fixture.CreateContext();
            Assert.False(await db.SaleDocuments.AnyAsync());
        }
        finally
        {
            await ClearAsync();
        }
    }

    /// <summary>The first request of a basket: the feed says <see cref="LockedRate"/>, and that copy is locked.</summary>
    private async Task<RateLock> PriceTheBasketAsync(Server server, decimal hasAltin = LockedRate)
    {
        await using (var clear = fixture.CreateContext())
            await clear.ExchangeRates.ExecuteDeleteAsync();

        await FeedSaysAsync(server, hasAltin, RungAt.AddSeconds(-10));

        await using var db = fixture.CreateContext();

        return await server.RequestOn(db).OpenLockAsync();
    }

    /// <summary>The outside job writes a has altın row, and the watcher notices it.</summary>
    private async Task FeedSaysAsync(Server server, decimal hasAltin, DateTimeOffset at)
    {
        await using var db = fixture.CreateContext();

        var row = new ExchangeRate
        {
            Provider = Provider.Harem,
            CurrencyCode = CurrencyCode.HAS_ALTIN,
            BuyingPrice = hasAltin,
            SellingPrice = hasAltin + 20m,
            QueryDate = at,
            RateDate = at,
        };
        db.ExchangeRates.Add(row);
        await db.SaveChangesAsync();

        server.Feed.Advance(row.Id);
    }

    /// <summary>
    /// Rings the ring up as the pipeline does: the lock the command names is pinned first, and only then
    /// does the handler run.
    /// </summary>
    private async Task<Result<int>> CompleteUnderLockAsync(
        Seeded tenant,
        Server server,
        Guid rateLockId,
        decimal price,
        string role = AppRoles.TenantAdmin
    )
    {
        var user = new FakeCurrentUser
        {
            UserId = tenant.OwnerId,
            Role = role,
            // Every seller who is not the owner stands in a store — a stock officer as much as counter
            // staff — and reaches its kasa through it. Without one the fiş stops at Vault.NotAssigned.
            StoreId = role == AppRoles.TenantAdmin ? null : tenant.StoreId,
        };
        await using var db = fixture.CreateContext(user);

        var exchangeRates = server.RequestOn(db);
        var (handler, command) = Fis(db, user, tenant, exchangeRates, price, rateLockId);

        return await new RateLockBehaviour<CompleteSaleDocumentCommand, Result<int>>(exchangeRates).Handle(
            command,
            cancellationToken => handler.Handle(command, cancellationToken),
            CancellationToken.None
        );
    }

    /// <summary>Rings the ring up for cash at <paramref name="price"/>, as its owner, through the real handler.</summary>
    /// <param name="ratesOn">
    /// The request's rate service, built over the request's own context. A stub ignores the context; the
    /// real service reads through it.
    /// </param>
    private async Task<Result<int>> CompleteAsync(
        Seeded tenant,
        Func<ApplicationDbContext, IExchangeRateService> ratesOn,
        decimal price
    )
    {
        var user = new FakeCurrentUser { UserId = tenant.OwnerId };
        await using var db = fixture.CreateContext(user);

        // The handler alone, with nothing in front of it to pin a lock: the id names none, and the fiş
        // is sealed on whatever copy the service reads live.
        var (handler, command) = Fis(db, user, tenant, ratesOn(db), price, rateLockId: Guid.NewGuid());

        return await handler.Handle(command, CancellationToken.None);
    }

    /// <summary>The ring sold for cash at <paramref name="price"/>, and the handler that rings it up.</summary>
    /// <remarks>
    /// One rate sheet and one <see cref="FineGramRates"/> between the handler's collaborators, the way one
    /// request's scope hands them out — and the real <see cref="ValuationService"/>, so every rate the fiş
    /// reads goes through the one <paramref name="exchangeRates"/>.
    /// </remarks>
    private static (CompleteSaleDocumentCommandHandler Handler, CompleteSaleDocumentCommand Command) Fis(
        ApplicationDbContext db,
        FakeCurrentUser user,
        Seeded tenant,
        IExchangeRateService exchangeRates,
        decimal price,
        Guid rateLockId
    )
    {
        var sheet = RateSheets.Fresh(db);
        var catalog = StubGoldCoinCatalog.Empty;
        var rates = new FineGramRates(exchangeRates);

        var handler = new CompleteSaleDocumentCommandHandler(
            db,
            user,
            new ValuationService(sheet, exchangeRates, catalog),
            catalog,
            exchangeRates,
            new VaultPosting(db),
            rates,
            new Valuer(sheet, catalog, rates),
            new FixedTimeProvider(RungAt),
            FakeScreening.Passing(),
            new LiraValuation(exchangeRates),
            IdentificationGates.For(db, new FixedTimeProvider(RungAt)),
            NullLogger<CompleteSaleDocumentCommandHandler>.Instance
        );

        var command = new CompleteSaleDocumentCommand(
            tenant.KasaId,
            CounterpartyId: null,
            DisplayCurrency.TRY,
            CurrentAccountUnit: null,
            OccurredAt: RungAt,
            Notes: null,
            Items: [new SaleItemInput(tenant.RingId, null, null, null, null, 1m, PriceBasis.PerUnit, price, null)],
            Tenders:
            [
                new SaleTenderInput(
                    TenderKind.Cash,
                    SettlementUnit.TRY,
                    Purity: null,
                    GoldCoinId: null,
                    Quantity: price,
                    PriceBasis.PerUnit,
                    Price: 1m,
                    Card: null,
                    SettlementVaultId: null,
                    Description: null
                ),
            ],
            RateLockId: rateLockId
        );

        return (handler, command);
    }

    private async Task<SaleDocument> ReadAsync(int documentId)
    {
        await using var db = fixture.CreateContext();

        return await db.SaleDocuments.AsNoTracking().Include(d => d.Tenders).SingleAsync(d => d.Id == documentId);
    }

    /// <summary>This tenant's has altın fiyatı in lira for today, or none. Replaced, not added to.</summary>
    private async Task SetTenantRateAsync(decimal? gramPrice)
    {
        await using var db = fixture.CreateContext();

        await db
            .TenantFineRates.IgnoreQueryFilters()
            .Where(r => r.TenantId == Tenant && r.Metal == FineMetal.Gold && r.Currency == DisplayCurrency.TRY)
            .ExecuteDeleteAsync(CancellationToken.None);

        if (gramPrice is { } price)
        {
            db.TenantFineRates.Add(
                new TenantFineRate
                {
                    TenantId = Tenant,
                    Metal = FineMetal.Gold,
                    Currency = DisplayCurrency.TRY,
                    GramPrice = price,
                    // A figure counts only on the day it is for — see TenantFineRate.Day.
                    Day = TimeProvider.System.GetTenantToday(),
                }
            );
        }

        await db.SaveChangesAsync(CancellationToken.None);
    }

    /// <summary>One store, one drawer, one 14-ayar ring on its shelf, and an account to sell it.</summary>
    private async Task<Seeded> SeedAsync(decimal netWeight, decimal workmanship)
    {
        await ClearAsync();

        await using var db = fixture.CreateContext();

        await db.VaultBalances.ExecuteDeleteAsync();
        await db.Products.ExecuteDeleteAsync();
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

        // The store's own kasa: the drawer a seller who is not an owner works by standing in the store.
        // It takes the store's tenant with it.
        var kasa = Vault.OpenStoreDefault(store, "Kasa");
        db.Vaults.Add(kasa);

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
            GrossWeight = netWeight,
            NetWeight = netWeight,
            Workmanship = workmanship,
        };
        db.Products.Add(ring);
        await db.SaveChangesAsync();

        return new Seeded(kasa.Id, ring.Id, owner.UserId!.Value, store.Id);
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
    }
}
