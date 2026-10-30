using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Compliance.Identification;
using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Application.Sales.CompleteSale;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace KuyumSmart.Tests.Sales;

/// <summary>
/// A basket that mixes kinds is refused by the handler before it has built, valued, added or saved
/// anything.
/// </summary>
/// <remarks>
/// <para><c>SaleProfitTests</c> pins what <c>Classify</c> decides. This pins <i>where</i> the handler
/// asks it: after the products are loaded — their pricing mode is the input — and before a single line
/// is priced. A refusal that came later would still return the right error while having asked the
/// valuation service for quotes, built the day's board and tracked lines for a document that never
/// exists.</para>
///
/// <para>Against a real server because the products are rows, and the transaction the handler runs
/// in is a real one.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class CompleteSaleMixedKindsTests(SqlServerFixture fixture)
{
    /// <summary><see cref="FakeCurrentUser"/>'s tenant, stamped by hand on every row seeded below.</summary>
    private const int Tenant = 1;

    private sealed record Seeded(int VaultId, int GoldRingId, int SilverBraceletId);

    /// <summary>Counts every quote asked for. A refusal that comes first asks for none.</summary>
    private sealed class CountingValuation : IValuationService
    {
        public int Calls { get; private set; }

        public Task<Result<ValuationResult>> ValueAsync(
            ValuableRef asset,
            decimal quantity,
            ValuationSide side,
            DisplayCurrency currency,
            CancellationToken cancellationToken = default
        )
        {
            Calls++;
            return Task.FromResult(Result.Success(ValuationResult.Unquoted()));
        }

        public Task<decimal?> QuotePureGoldAsync(
            ValuationSide side,
            DisplayCurrency currency,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException("A fiş never quotes the has line.");
    }

    [RequiresDockerFact]
    public async Task AGoldRingBesideASilverBracelet_IsRefusedBeforeAnythingIsBuiltOrSaved()
    {
        var tenant = await SeedAsync();

        var user = new FakeCurrentUser();
        await using var db = fixture.CreateContext(user);

        var feed = new StubExchangeRateService(gramRate: 7_000m, silverGramRate: 60m);
        var rates = new FineGramRates(feed);
        var valuation = new CountingValuation();
        var catalog = StubGoldCoinCatalog.Empty;

        var handler = new CompleteSaleDocumentCommandHandler(
            db,
            user,
            valuation,
            catalog,
            feed,
            new VaultPosting(db),
            rates,
            new Valuer(RateSheets.Fresh(db), catalog, rates),
            new FixedTimeProvider(new DateTimeOffset(2026, 9, 16, 12, 0, 0, TimeSpan.Zero)),
            FakeScreening.Passing(),
            new LiraValuation(feed),
            IdentificationGates.For(
                db,
                new FixedTimeProvider(new DateTimeOffset(2026, 9, 16, 12, 0, 0, TimeSpan.Zero))
            ),
            NullLogger<CompleteSaleDocumentCommandHandler>.Instance
        );

        var command = new CompleteSaleDocumentCommand(
            tenant.VaultId,
            CounterpartyId: null,
            DisplayCurrency.TRY,
            CurrentAccountUnit: null,
            OccurredAt: null,
            Notes: null,
            Items:
            [
                new SaleItemInput(tenant.GoldRingId, null, null, null, null, 1m, PriceBasis.PerUnit, 12_000m, null),
                new SaleItemInput(
                    tenant.SilverBraceletId,
                    null,
                    null,
                    null,
                    null,
                    1m,
                    PriceBasis.PerUnit,
                    3_000m,
                    null
                ),
            ],
            Tenders:
            [
                new SaleTenderInput(
                    TenderKind.Cash,
                    SettlementUnit.TRY,
                    null,
                    null,
                    15_000m,
                    PriceBasis.PerUnit,
                    1m,
                    null,
                    null,
                    null
                ),
            ],
            RateLockId: Guid.NewGuid()
        );

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal(SaleErrors.MixedKinds, result.Error);

        // Nothing was priced: no line was built, so nobody was asked for a quote.
        Assert.Equal(0, valuation.Calls);

        // Nothing was valued: building the board settles every has altın rate for the request, after
        // which a typed one is refused. It is still accepted, so the board was never built.
        rates.Declare(DisplayCurrency.TRY, 7_000m);

        // Nothing was added or changed in the handler's own unit of work. A failed transaction rolls
        // back without clearing the tracker, so anything it had added would still be here.
        Assert.DoesNotContain(
            db.ChangeTracker.Entries(),
            entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted
        );

        // And nothing reached the database: no fiş, no movement, no number spent, no piece sold.
        await using var check = fixture.CreateContext();

        Assert.False(await check.SaleDocuments.AnyAsync());
        Assert.False(await check.VaultMovements.AnyAsync());
        Assert.False(await check.SaleDocumentCounters.AnyAsync());
        Assert.All(
            await check.Products.Where(p => p.Id == tenant.GoldRingId || p.Id == tenant.SilverBraceletId).ToListAsync(),
            product =>
            {
                Assert.Equal(ProductState.Active, product.State);
                Assert.Null(product.SoldAt);
            }
        );
    }

    /// <summary>One store, one drawer, and two pieces on its shelf in two different metals.</summary>
    private async Task<Seeded> SeedAsync()
    {
        await using var db = fixture.CreateContext();

        // Each test owns the tables it reads: a document, a movement or a counter left behind by a
        // neighbour would make "nothing was written" unprovable.
        await db.SaleDocuments.ExecuteDeleteAsync();
        await db.SaleDocumentCounters.ExecuteDeleteAsync();
        await db.VaultMovements.ExecuteDeleteAsync();
        await db.VaultTransactions.ExecuteDeleteAsync();
        await db.VaultBalances.ExecuteDeleteAsync();
        await db.Products.ExecuteDeleteAsync();
        await db.Vaults.ExecuteDeleteAsync();
        await db.Categories.ExecuteDeleteAsync();
        await db.PriceScreens.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.Stores.ExecuteDeleteAsync();

        // The tenant outlives the tables above it, and has to exist at all: `Stores` carries a real
        // foreign key to it.
        if (!await db.Tenants.AnyAsync())
        {
            db.Tenants.Add(new Tenant { Name = "Goldman" });
            await db.SaveChangesAsync();
        }

        var store = new Store { TenantId = Tenant, Name = "Avcılar" };
        var category = new Category { Code = "YZK", Name = "Yüzük" };
        db.Stores.Add(store);
        db.Categories.Add(category);
        await db.SaveChangesAsync();

        var vault = Vault.OpenDrawer("Kasa", store.Id);
        vault.TenantId = Tenant;
        db.Vaults.Add(vault);

        var ring = Piece(store.Id, category.Id, "YZK-0001", MetalType.Gold, Karat.Karat14, 0.272m);
        var bracelet = Piece(store.Id, category.Id, "BLZ-0001", MetalType.Silver, Karat.Silver925, 0.075m);
        db.Products.AddRange(ring, bracelet);
        await db.SaveChangesAsync();

        return new Seeded(vault.Id, ring.Id, bracelet.Id);
    }

    private static Product Piece(
        int storeId,
        int categoryId,
        string code,
        MetalType metal,
        Karat purity,
        decimal workmanship
    ) =>
        new()
        {
            TenantId = Tenant,
            StoreId = storeId,
            CategoryId = categoryId,
            Code = code,
            State = ProductState.Active,
            PricingMode = PricingMode.GramBased,
            MetalType = metal,
            Purity = purity,
            GrossWeight = 2.00m,
            NetWeight = 2.00m,
            Workmanship = workmanship,
        };
}
