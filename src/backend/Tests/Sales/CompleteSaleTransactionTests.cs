using KuyumSmart.Application.Common.Interfaces.Services;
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
/// writes in its own transaction, beside the document whose id they carry.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class CompleteSaleTransactionTests(SqlServerFixture fixture)
{
    /// <summary><see cref="FakeCurrentUser"/>'s tenant, stamped by hand on every row seeded below.</summary>
    private const int Tenant = 1;

    private static readonly DateTimeOffset RungAt = new(2026, 9, 16, 12, 0, 0, TimeSpan.Zero);

    private sealed record Shop(int KasaId, int DepoId, int BankId, int RingId);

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

    private async Task<int> CompleteAsync(Shop shop)
    {
        var user = new FakeCurrentUser();
        await using var db = fixture.CreateContext(user);

        var feed = new StubExchangeRateService(gramRate: 7_000m, silverGramRate: 60m);
        var rates = new PureGoldRates(feed);
        var catalog = StubGoldCoinCatalog.Empty;

        var handler = new CompleteSaleDocumentCommandHandler(
            db,
            user,
            new NoQuotes(),
            catalog,
            feed,
            new VaultPosting(db),
            rates,
            new Valuer(new TenantRateSheet(db, user), catalog, feed, rates),
            new FixedTimeProvider(RungAt.AddHours(1)),
            NullLogger<CompleteSaleDocumentCommandHandler>.Instance
        );

        var result = await handler.Handle(
            new CompleteSaleDocumentCommand(
                shop.KasaId,
                CustomerId: null,
                DisplayCurrency.TRY,
                CurrentAccountUnit: null,
                OccurredAt: RungAt,
                Notes: null,
                Items: [new SaleItemInput(shop.RingId, null, null, null, null, 1m, PriceBasis.PerUnit, 12_000m, null)],
                Tenders:
                [
                    new SaleTenderInput(
                        TenderKind.CreditCard,
                        SettlementUnit.TRY,
                        Purity: null,
                        GoldCoinId: null,
                        Quantity: 12_000m,
                        PriceBasis.PerUnit,
                        Price: 1m,
                        new SaleTenderCardInput(Instalments: 1, CommissionRate: 0m, CommissionBearer.Store),
                        SettlementVaultId: shop.BankId,
                        Description: null
                    ),
                ],
                AcceptLoss: true
            ),
            CancellationToken.None
        );

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        return result.Value;
    }

    /// <summary>One store with two drawers, a bank account, and a ring on the shelf.</summary>
    private async Task<Shop> SeedAsync()
    {
        await ClearAsync();

        await using var db = fixture.CreateContext();

        await db.VaultBalances.ExecuteDeleteAsync();
        await db.Products.ExecuteDeleteAsync();
        await db.Vaults.ExecuteDeleteAsync();
        await db.Categories.ExecuteDeleteAsync();
        await db.Stores.ExecuteDeleteAsync();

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

        var kasa = Vault.OpenDrawer("Kasa", store.Id);
        var depo = Vault.OpenDrawer("Depo", store.Id);
        var bank = Vault.OpenBankAccount("Garanti POS", SettlementUnit.TRY);
        foreach (var vault in new[] { kasa, depo, bank })
            vault.TenantId = Tenant;
        db.Vaults.AddRange(kasa, depo, bank);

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

        return new Shop(kasa.Id, depo.Id, bank.Id, ring.Id);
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
