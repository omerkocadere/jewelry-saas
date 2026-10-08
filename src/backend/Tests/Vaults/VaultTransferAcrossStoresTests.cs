using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Application.VaultTransfers.Common;
using KuyumSmart.Application.VaultTransfers.Create;
using KuyumSmart.Application.VaultTransfers.GetList;
using KuyumSmart.Application.VaultTransfers.GetVaults;
using KuyumSmart.Application.VaultTransfers.Review;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Infrastructure.Services;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// One rule for every transfer: it leaves the source, waits in transit, and lands only when someone who
/// works the target accepts it — in one store or across two.
/// </summary>
/// <remarks>
/// <para><b>Against a real server</b>, because every claim is about rows and joins: the balances the
/// transfer moves, who "works" a drawer, and the list a seller is shown.</para>
///
/// <para>Two stores, Avcılar and Kadıköy, each with its kasa; Avcılar has a second drawer, Kadıköy a
/// vitrin; one TRY account at Garanti. Avcılar's kasa opens with ₺100.000. The two sellers are the one
/// StoreStaff account standing in each store in turn — what the rule reads is the store, not the name.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class VaultTransferAcrossStoresTests(SqlServerFixture fixture)
{
    private const int Tenant = 1;

    private static readonly DateTimeOffset Morning = new(2026, 10, 8, 9, 0, 0, TimeSpan.Zero);

    private static readonly ValuableRef Lira = ValuableRef.Cash(SettlementUnit.TRY);

    private sealed record Shop(
        int AvcilarKasaId,
        int AvcilarVitrinId,
        int KadikoyKasaId,
        int KadikoyVitrinId,
        int BankId,
        FakeCurrentUser AvcilarSeller,
        FakeCurrentUser KadikoySeller
    );

    private async Task<Shop> SeedAsync()
    {
        await ClearAsync();

        await using var db = fixture.CreateContext();

        await db.Counterparties.ExecuteDeleteAsync();
        await db.Products.ExecuteDeleteAsync();
        await db.VaultBalances.ExecuteDeleteAsync();
        await db.Vaults.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.PriceScreens.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.Stores.IgnoreQueryFilters().ExecuteDeleteAsync();

        if (!await db.Tenants.AnyAsync())
        {
            db.Tenants.Add(new Tenant { Name = "Goldman" });
            await db.SaveChangesAsync();
        }

        var seller = await CounterSeller.EnsureAsync(db);

        var avcilar = new Store { TenantId = Tenant, Name = "Avcılar" };
        var kadikoy = new Store { TenantId = Tenant, Name = "Kadıköy" };
        db.Stores.AddRange(avcilar, kadikoy);
        await db.SaveChangesAsync();

        var avcilarKasa = Vault.OpenStoreDefault(avcilar, "Avcılar Kasası");
        var avcilarVitrin = Vault.OpenDrawer("Avcılar Vitrin", avcilar.Id);
        var kadikoyKasa = Vault.OpenStoreDefault(kadikoy, "Kadıköy Kasası");
        var kadikoyVitrin = Vault.OpenDrawer("Kadıköy Vitrin", kadikoy.Id);
        var bank = Vault.OpenBankAccount("Garanti TL", SettlementUnit.TRY);
        foreach (var vault in new[] { avcilarVitrin, kadikoyVitrin, bank })
            vault.TenantId = Tenant;
        db.Vaults.AddRange(avcilarKasa, avcilarVitrin, kadikoyKasa, kadikoyVitrin, bank);
        await db.SaveChangesAsync();

        // Avcılar's kasa opens the day with ₺100.000.
        var yesterday = Morning.AddDays(-1);
        var openingDay = VaultTransaction.Open(avcilarKasa.Id, VaultSourceKind.Manual, sourceId: null, yesterday);
        openingDay.TenantId = Tenant;
        var opening = VaultMovement.Create(
            openingDay,
            Lira,
            100_000m,
            VaultMovementType.OpeningBalance,
            new VaultMovementContext(yesterday, null, "Ayşe")
        );
        var till = VaultBalance.Open(avcilarKasa.Id, Lira);
        Assert.True(till.TryApply(opening));
        db.VaultMovements.Add(opening);
        db.VaultBalances.Add(till);
        await db.SaveChangesAsync();

        return new Shop(
            avcilarKasa.Id,
            avcilarVitrin.Id,
            kadikoyKasa.Id,
            kadikoyVitrin.Id,
            bank.Id,
            new FakeCurrentUser { Role = seller.Role, UserId = seller.UserId, StoreId = avcilar.Id },
            new FakeCurrentUser { Role = seller.Role, UserId = seller.UserId, StoreId = kadikoy.Id }
        );
    }

    /// <summary>Clears what this class writes that holds a drawer in place — before each test and after it.</summary>
    private async Task ClearAsync()
    {
        await using var db = fixture.CreateContext();

        await db.VaultTransferItems.ExecuteDeleteAsync();
        await db.VaultTransfers.ExecuteDeleteAsync();
        await db.Notifications.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.CurrentAccountEntries.ExecuteDeleteAsync();
        await db.CurrentAccounts.ExecuteDeleteAsync();
        await db.VaultMovements.ExecuteDeleteAsync();
        await db.VaultTransactions.ExecuteDeleteAsync();
        await db.VaultBalances.ExecuteDeleteAsync();
    }

    private async Task<Result<int>> StartAsync(ICurrentUser user, int sourceId, int targetId, decimal amount)
    {
        await using var db = fixture.CreateContext(user);

        var handler = new CreateVaultTransferCommandHandler(
            db,
            new VaultPosting(db),
            user,
            new RoleQueries(db),
            new NotificationEventBus(),
            StubGoldCoinCatalog.Empty,
            new FixedTimeProvider(Morning)
        );

        return await handler.Handle(
            new CreateVaultTransferCommand(
                sourceId,
                targetId,
                [EmptyDrawer.Cash(SettlementUnit.TRY, amount)],
                OccurredAt: null,
                Description: null
            ),
            CancellationToken.None
        );
    }

    private async Task<Result> ReviewAsync(ICurrentUser user, int transferId, VaultTransferDecision decision)
    {
        await using var db = fixture.CreateContext(user);

        var handler = new ReviewVaultTransferCommandHandler(
            db,
            new VaultPosting(db),
            user,
            new RoleQueries(db),
            new NotificationEventBus(),
            new FixedTimeProvider(Morning)
        );

        return await handler.Handle(
            new ReviewVaultTransferCommand(transferId, decision, ReviewNote: null),
            CancellationToken.None
        );
    }

    private async Task<decimal> LiraInAsync(int vaultId)
    {
        await using var db = fixture.CreateContext();

        return await db
            .VaultBalances.Where(b => b.VaultId == vaultId && b.Kind == ValuableKind.Cash && b.Currency == SettlementUnit.TRY)
            .Select(b => b.Quantity)
            .SingleOrDefaultAsync();
    }

    private async Task<VaultTransferStatus> StatusOfAsync(int transferId)
    {
        await using var db = fixture.CreateContext();

        return await db.VaultTransfers.Where(t => t.Id == transferId).Select(t => t.Status).SingleAsync();
    }

    /// <summary>The transfers the list returns this user for a query, newest first.</summary>
    private async Task<IReadOnlyCollection<VaultTransferDto>> ListAsync(ICurrentUser user, GetVaultTransfersQuery query)
    {
        await using var db = fixture.CreateContext(user);

        var valuer = new Valuer(
            RateSheets.Fresh(db, user),
            StubGoldCoinCatalog.Empty,
            new FineGramRates(new StubExchangeRateService(7_000m))
        );

        var page = await new GetVaultTransfersQueryHandler(db, user, valuer).Handle(query, CancellationToken.None);

        Assert.True(page.IsSuccess, page.IsFailure ? page.Error.Code : null);
        return page.Value.Items;
    }

    /// <summary>How many pending transfers the list says are waiting on this user's decision.</summary>
    private async Task<int> AwaitingAsync(ICurrentUser user) =>
        (await ListAsync(user, new GetVaultTransfersQuery { AwaitingMyReview = true })).Count;

    [RequiresDockerFact]
    public async Task ASeller_SendsMoneyToAnotherStore_AndItWaitsInTransit()
    {
        var shop = await SeedAsync();

        try
        {
            var started = await StartAsync(shop.AvcilarSeller, shop.AvcilarKasaId, shop.KadikoyKasaId, 60_000m);

            Assert.True(started.IsSuccess, started.IsFailure ? started.Error.Code : null);
            Assert.Equal(VaultTransferStatus.Pending, await StatusOfAsync(started.Value));

            // Left Avcılar at once; has not reached Kadıköy — it is in neither.
            Assert.Equal(40_000m, await LiraInAsync(shop.AvcilarKasaId));
            Assert.Equal(0m, await LiraInAsync(shop.KadikoyKasaId));
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task ATransferInsideOneStore_WaitsToo_ThereIsNoWayToLandItAtOnce()
    {
        var shop = await SeedAsync();

        try
        {
            var started = await StartAsync(shop.AvcilarSeller, shop.AvcilarKasaId, shop.AvcilarVitrinId, 10_000m);

            Assert.True(started.IsSuccess, started.IsFailure ? started.Error.Code : null);
            Assert.Equal(VaultTransferStatus.Pending, await StatusOfAsync(started.Value));
            Assert.Equal(90_000m, await LiraInAsync(shop.AvcilarKasaId));
            Assert.Equal(0m, await LiraInAsync(shop.AvcilarVitrinId));
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task AnAdmin_SendsMoneyToABankAccount_AndItWaitsToo()
    {
        var shop = await SeedAsync();

        try
        {
            var started = await StartAsync(new FakeCurrentUser(), shop.AvcilarKasaId, shop.BankId, 25_000m);

            Assert.True(started.IsSuccess, started.IsFailure ? started.Error.Code : null);
            Assert.Equal(VaultTransferStatus.Pending, await StatusOfAsync(started.Value));
            Assert.Equal(0m, await LiraInAsync(shop.BankId));
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task TheOtherStoresSeller_AcceptsIt_AndTheMoneyLands()
    {
        var shop = await SeedAsync();

        try
        {
            var started = await StartAsync(shop.AvcilarSeller, shop.AvcilarKasaId, shop.KadikoyKasaId, 60_000m);

            var accepted = await ReviewAsync(shop.KadikoySeller, started.Value, VaultTransferDecision.Approve);

            Assert.True(accepted.IsSuccess, accepted.IsFailure ? accepted.Error.Code : null);
            Assert.Equal(VaultTransferStatus.Approved, await StatusOfAsync(started.Value));
            Assert.Equal(40_000m, await LiraInAsync(shop.AvcilarKasaId));
            Assert.Equal(60_000m, await LiraInAsync(shop.KadikoyKasaId));
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task RefusingIt_SendsTheMoneyBackToTheSource()
    {
        var shop = await SeedAsync();

        try
        {
            var started = await StartAsync(shop.AvcilarSeller, shop.AvcilarKasaId, shop.KadikoyKasaId, 60_000m);

            var refused = await ReviewAsync(shop.KadikoySeller, started.Value, VaultTransferDecision.Reject);

            Assert.True(refused.IsSuccess, refused.IsFailure ? refused.Error.Code : null);
            Assert.Equal(VaultTransferStatus.Rejected, await StatusOfAsync(started.Value));
            Assert.Equal(100_000m, await LiraInAsync(shop.AvcilarKasaId));
            Assert.Equal(0m, await LiraInAsync(shop.KadikoyKasaId));
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task ASellerWhoDoesNotWorkTheTarget_CannotAcceptIt()
    {
        var shop = await SeedAsync();

        try
        {
            var started = await StartAsync(shop.AvcilarSeller, shop.AvcilarKasaId, shop.KadikoyKasaId, 60_000m);

            // Avcılar's seller works Avcılar's kasa, not Kadıköy's.
            var refused = await ReviewAsync(shop.AvcilarSeller, started.Value, VaultTransferDecision.Approve);

            Assert.True(refused.IsFailure);
            Assert.Equal(VaultErrors.NotAssigned.Code, refused.Error.Code);
            Assert.Equal(VaultTransferStatus.Pending, await StatusOfAsync(started.Value));
            Assert.Equal(0m, await LiraInAsync(shop.KadikoyKasaId));
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task ASeller_CannotSendFromAnotherStoresKasa_AndNothingIsWritten()
    {
        var shop = await SeedAsync();

        try
        {
            var started = await StartAsync(shop.KadikoySeller, shop.AvcilarKasaId, shop.KadikoyKasaId, 60_000m);

            Assert.True(started.IsFailure);
            Assert.Equal(VaultErrors.NotAssigned.Code, started.Error.Code);

            await using var db = fixture.CreateContext();
            Assert.False(await db.VaultTransfers.AnyAsync());
            Assert.Equal(100_000m, await LiraInAsync(shop.AvcilarKasaId));
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task TheMenuBadge_CountsOnlyWhatTheUserMayAccept()
    {
        var shop = await SeedAsync();

        try
        {
            var started = await StartAsync(shop.AvcilarSeller, shop.AvcilarKasaId, shop.KadikoyKasaId, 60_000m);
            Assert.True(started.IsSuccess, started.IsFailure ? started.Error.Code : null);

            // Kadıköy works the target; Avcılar sent it and works only the source; the admin reaches both.
            Assert.Equal(1, await AwaitingAsync(shop.KadikoySeller));
            Assert.Equal(0, await AwaitingAsync(shop.AvcilarSeller));
            Assert.Equal(1, await AwaitingAsync(new FakeCurrentUser()));

            await ReviewAsync(shop.KadikoySeller, started.Value, VaultTransferDecision.Reject);

            Assert.Equal(0, await AwaitingAsync(shop.KadikoySeller));
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task TheList_NarrowsByEitherEnd_ByWhoStartedItAndByWhoDecidedIt()
    {
        var shop = await SeedAsync();

        try
        {
            var first = await StartAsync(shop.AvcilarSeller, shop.AvcilarKasaId, shop.KadikoyKasaId, 10m);
            var second = await StartAsync(shop.AvcilarSeller, shop.AvcilarKasaId, shop.AvcilarVitrinId, 20m);
            await ReviewAsync(shop.KadikoySeller, first.Value, VaultTransferDecision.Reject);

            // The fixture's context stamps no audit columns, so say who started each.
            await using (var db = fixture.CreateContext())
            {
                await db
                    .VaultTransfers.Where(t => t.Id == first.Value)
                    .ExecuteUpdateAsync(s => s.SetProperty(t => t.CreatedBy, (int?)101));
                await db
                    .VaultTransfers.Where(t => t.Id == second.Value)
                    .ExecuteUpdateAsync(s => s.SetProperty(t => t.CreatedBy, (int?)102));
            }

            var admin = new FakeCurrentUser();
            var decider = shop.KadikoySeller.UserId!.Value;

            async Task<int[]> Ids(GetVaultTransfersQuery query) =>
                [.. (await ListAsync(admin, query)).Select(t => t.Id).Order()];

            int[] both = [.. new[] { first.Value, second.Value }.Order()];

            Assert.Equal(both, await Ids(new GetVaultTransfersQuery()));
            Assert.Equal(both, await Ids(new GetVaultTransfersQuery { SourceVaultId = shop.AvcilarKasaId }));
            Assert.Equal([first.Value], await Ids(new GetVaultTransfersQuery { TargetVaultId = shop.KadikoyKasaId }));
            Assert.Equal([second.Value], await Ids(new GetVaultTransfersQuery { TargetVaultId = shop.AvcilarVitrinId }));
            Assert.Empty(await Ids(new GetVaultTransfersQuery { SourceVaultId = shop.KadikoyKasaId }));

            Assert.Equal([second.Value], await Ids(new GetVaultTransfersQuery { InitiatedByUserIds = [102] }));
            Assert.Equal(both, await Ids(new GetVaultTransfersQuery { InitiatedByUserIds = [101, 102] }));

            // Only the refused one has a decider; naming one leaves the still-pending one out.
            Assert.Equal([first.Value], await Ids(new GetVaultTransfersQuery { ReviewedByUserIds = [decider] }));
            Assert.Empty(await Ids(new GetVaultTransfersQuery { ReviewedByUserIds = [999_999] }));

            // An empty selection is no filter, never "nobody".
            Assert.Equal(both, await Ids(new GetVaultTransfersQuery { InitiatedByUserIds = [], ReviewedByUserIds = [] }));
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task TheTransferList_NamesTheOtherStoresKasa_ButNotItsOtherDrawersOrTheAccounts()
    {
        var shop = await SeedAsync();

        try
        {
            await using var db = fixture.CreateContext(shop.AvcilarSeller);
            var options = (
                await new GetTransferVaultsQueryHandler(db, shop.AvcilarSeller).Handle(
                    new GetTransferVaultsQuery(),
                    CancellationToken.None
                )
            ).Value;

            Assert.True(Assert.Single(options, o => o.Id == shop.AvcilarKasaId).CanWork);
            Assert.Contains(options, o => o.Id == shop.AvcilarVitrinId);

            // Named so it can be sent to — and not worked, so it is never offered as a source.
            var theirs = Assert.Single(options, o => o.Id == shop.KadikoyKasaId);
            Assert.False(theirs.CanWork);
            Assert.True(theirs.IsStoreDefault);

            Assert.DoesNotContain(options, o => o.Id == shop.KadikoyVitrinId);
            Assert.DoesNotContain(options, o => o.Id == shop.BankId);
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task AnAdmin_SeesEveryVault_OnTheTransferList()
    {
        var shop = await SeedAsync();

        try
        {
            var admin = new FakeCurrentUser();
            await using var db = fixture.CreateContext(admin);
            var options = (
                await new GetTransferVaultsQueryHandler(db, admin).Handle(
                    new GetTransferVaultsQuery(),
                    CancellationToken.None
                )
            ).Value;

            Assert.Equal(
                new[] { shop.AvcilarKasaId, shop.AvcilarVitrinId, shop.KadikoyKasaId, shop.KadikoyVitrinId, shop.BankId }.Order(),
                options.Select(o => o.Id).Order()
            );
            Assert.All(options, o => Assert.True(o.CanWork));
        }
        finally
        {
            await ClearAsync();
        }
    }
}
