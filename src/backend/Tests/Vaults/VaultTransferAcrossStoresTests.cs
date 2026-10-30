using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Application.VaultTransfers.Cancel;
using KuyumSmart.Application.VaultTransfers.Common;
using KuyumSmart.Application.VaultTransfers.Create;
using KuyumSmart.Application.VaultTransfers.GetDetail;
using KuyumSmart.Application.VaultTransfers.GetList;
using KuyumSmart.Application.VaultTransfers.GetVaults;
using KuyumSmart.Application.VaultTransfers.Review;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Notifications;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Infrastructure.Data;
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

    private sealed record Seeded(
        int AvcilarKasaId,
        int AvcilarVitrinId,
        int KadikoyKasaId,
        int KadikoyVitrinId,
        int BankId,
        FakeCurrentUser AvcilarSeller,
        FakeCurrentUser KadikoySeller
    );

    private async Task<Seeded> SeedAsync()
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

        return new Seeded(
            avcilarKasa.Id,
            avcilarVitrin.Id,
            kadikoyKasa.Id,
            kadikoyVitrin.Id,
            bank.Id,
            new FakeCurrentUser
            {
                Role = seller.Role,
                UserId = seller.UserId,
                StoreId = avcilar.Id,
            },
            new FakeCurrentUser
            {
                Role = seller.Role,
                UserId = seller.UserId,
                StoreId = kadikoy.Id,
            }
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
            .VaultBalances.Where(b =>
                b.VaultId == vaultId && b.Kind == ValuableKind.Cash && b.Currency == SettlementUnit.TRY
            )
            .Select(b => b.Quantity)
            .SingleOrDefaultAsync();
    }

    private async Task<VaultTransferStatus> StatusOfAsync(int transferId)
    {
        await using var db = fixture.CreateContext();

        return await db.VaultTransfers.Where(t => t.Id == transferId).Select(t => t.Status).SingleAsync();
    }

    private static Valuer ValuerOver(ApplicationDbContext db) =>
        new(RateSheets.Fresh(db), StubGoldCoinCatalog.Empty, new FineGramRates(new StubExchangeRateService(7_000m)));

    /// <summary>The transfers the list returns this user for a query, newest first.</summary>
    private async Task<IReadOnlyCollection<VaultTransferDto>> ListAsync(ICurrentUser user, GetVaultTransfersQuery query)
    {
        await using var db = fixture.CreateContext(user);

        var page = await new GetVaultTransfersQueryHandler(db, user, ValuerOver(db)).Handle(
            query,
            CancellationToken.None
        );

        Assert.True(page.IsSuccess, page.IsFailure ? page.Error.Code : null);
        return page.Value.Items;
    }

    /// <summary>One transfer as its dialog reads it for this user.</summary>
    private async Task<Result<VaultTransferDto>> DetailAsync(ICurrentUser user, int transferId)
    {
        await using var db = fixture.CreateContext(user);

        return await new GetVaultTransferQueryHandler(db, user, ValuerOver(db)).Handle(
            new GetVaultTransferQuery(transferId),
            CancellationToken.None
        );
    }

    private async Task<Result> CancelAsync(ICurrentUser user, int transferId)
    {
        await using var db = fixture.CreateContext(user);

        return await new CancelVaultTransferCommandHandler(
            db,
            new VaultPosting(db),
            user,
            new RoleQueries(db),
            new NotificationEventBus(),
            new FixedTimeProvider(Morning)
        ).Handle(new CancelVaultTransferCommand(transferId, Note: null), CancellationToken.None);
    }

    /// <summary>
    /// Says who started a transfer. The fixture's context stamps no audit columns, so a test about the
    /// person who sent it has to name them.
    /// </summary>
    private async Task StartedByAsync(int transferId, int userId)
    {
        await using var db = fixture.CreateContext();

        await db
            .VaultTransfers.Where(t => t.Id == transferId)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.CreatedBy, (int?)userId));
    }

    /// <summary>How many pending transfers the list says are waiting on this user's decision.</summary>
    private async Task<int> AwaitingAsync(ICurrentUser user) =>
        (await ListAsync(user, new GetVaultTransfersQuery { AwaitingMyReview = true })).Count;

    [RequiresDockerFact]
    public async Task ASeller_SendsMoneyToAnotherStore_AndItWaitsInTransit()
    {
        var tenant = await SeedAsync();

        try
        {
            var started = await StartAsync(tenant.AvcilarSeller, tenant.AvcilarKasaId, tenant.KadikoyKasaId, 60_000m);

            Assert.True(started.IsSuccess, started.IsFailure ? started.Error.Code : null);
            Assert.Equal(VaultTransferStatus.Pending, await StatusOfAsync(started.Value));

            // Left Avcılar at once; has not reached Kadıköy — it is in neither.
            Assert.Equal(40_000m, await LiraInAsync(tenant.AvcilarKasaId));
            Assert.Equal(0m, await LiraInAsync(tenant.KadikoyKasaId));
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task ATransferInsideOneStore_WaitsToo_ThereIsNoWayToLandItAtOnce()
    {
        var tenant = await SeedAsync();

        try
        {
            var started = await StartAsync(tenant.AvcilarSeller, tenant.AvcilarKasaId, tenant.AvcilarVitrinId, 10_000m);

            Assert.True(started.IsSuccess, started.IsFailure ? started.Error.Code : null);
            Assert.Equal(VaultTransferStatus.Pending, await StatusOfAsync(started.Value));
            Assert.Equal(90_000m, await LiraInAsync(tenant.AvcilarKasaId));
            Assert.Equal(0m, await LiraInAsync(tenant.AvcilarVitrinId));
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task AnAdmin_SendsMoneyToABankAccount_AndItWaitsToo()
    {
        var tenant = await SeedAsync();

        try
        {
            var started = await StartAsync(new FakeCurrentUser(), tenant.AvcilarKasaId, tenant.BankId, 25_000m);

            Assert.True(started.IsSuccess, started.IsFailure ? started.Error.Code : null);
            Assert.Equal(VaultTransferStatus.Pending, await StatusOfAsync(started.Value));
            Assert.Equal(0m, await LiraInAsync(tenant.BankId));
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task TheOtherStoresSeller_AcceptsIt_AndTheMoneyLands()
    {
        var tenant = await SeedAsync();

        try
        {
            var started = await StartAsync(tenant.AvcilarSeller, tenant.AvcilarKasaId, tenant.KadikoyKasaId, 60_000m);

            var accepted = await ReviewAsync(tenant.KadikoySeller, started.Value, VaultTransferDecision.Approve);

            Assert.True(accepted.IsSuccess, accepted.IsFailure ? accepted.Error.Code : null);
            Assert.Equal(VaultTransferStatus.Approved, await StatusOfAsync(started.Value));
            Assert.Equal(40_000m, await LiraInAsync(tenant.AvcilarKasaId));
            Assert.Equal(60_000m, await LiraInAsync(tenant.KadikoyKasaId));
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task RefusingIt_SendsTheMoneyBackToTheSource()
    {
        var tenant = await SeedAsync();

        try
        {
            var started = await StartAsync(tenant.AvcilarSeller, tenant.AvcilarKasaId, tenant.KadikoyKasaId, 60_000m);

            var refused = await ReviewAsync(tenant.KadikoySeller, started.Value, VaultTransferDecision.Reject);

            Assert.True(refused.IsSuccess, refused.IsFailure ? refused.Error.Code : null);
            Assert.Equal(VaultTransferStatus.Rejected, await StatusOfAsync(started.Value));
            Assert.Equal(100_000m, await LiraInAsync(tenant.AvcilarKasaId));
            Assert.Equal(0m, await LiraInAsync(tenant.KadikoyKasaId));
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task ASellerWhoDoesNotWorkTheTarget_CannotAcceptIt()
    {
        var tenant = await SeedAsync();

        try
        {
            var started = await StartAsync(tenant.AvcilarSeller, tenant.AvcilarKasaId, tenant.KadikoyKasaId, 60_000m);

            // Avcılar's seller works Avcılar's kasa, not Kadıköy's.
            var refused = await ReviewAsync(tenant.AvcilarSeller, started.Value, VaultTransferDecision.Approve);

            Assert.True(refused.IsFailure);
            Assert.Equal(VaultErrors.NotAssigned.Code, refused.Error.Code);
            Assert.Equal(VaultTransferStatus.Pending, await StatusOfAsync(started.Value));
            Assert.Equal(0m, await LiraInAsync(tenant.KadikoyKasaId));
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task ASeller_CannotSendFromAnotherStoresKasa_AndNothingIsWritten()
    {
        var tenant = await SeedAsync();

        try
        {
            var started = await StartAsync(tenant.KadikoySeller, tenant.AvcilarKasaId, tenant.KadikoyKasaId, 60_000m);

            Assert.True(started.IsFailure);
            Assert.Equal(VaultErrors.NotAssigned.Code, started.Error.Code);

            await using var db = fixture.CreateContext();
            Assert.False(await db.VaultTransfers.AnyAsync());
            Assert.Equal(100_000m, await LiraInAsync(tenant.AvcilarKasaId));
        }
        finally
        {
            await ClearAsync();
        }
    }

    /// <summary>
    /// A seller names what the transfer list shows them and nothing else: Kadıköy's vitrin and the bank
    /// account are not on it, so sending to either by id reads as an id that names nothing — the same
    /// answer a made-up id gets — and nothing leaves the kasa.
    /// </summary>
    [RequiresDockerFact]
    public async Task ASeller_CannotNameAnotherStoresDrawerOrAnAccount_AsTheTarget()
    {
        var tenant = await SeedAsync();

        try
        {
            foreach (var hidden in new[] { tenant.KadikoyVitrinId, tenant.BankId })
            {
                var started = await StartAsync(tenant.AvcilarSeller, tenant.AvcilarKasaId, hidden, 10_000m);

                Assert.Equal(VaultErrors.NotFound(hidden).Code, started.Error.Code);
            }

            await using var db = fixture.CreateContext();
            Assert.False(await db.VaultTransfers.AnyAsync());
            Assert.Equal(100_000m, await LiraInAsync(tenant.AvcilarKasaId));
        }
        finally
        {
            await ClearAsync();
        }
    }

    /// <summary>
    /// Kadıköy's kasa is closed while a transfer into it waits. Accepting it now would land the money in
    /// a drawer no picker shows and nothing can move out of, so it is refused; refusing the transfer
    /// still works, and sends the money home.
    /// </summary>
    [RequiresDockerFact]
    public async Task ATargetClosedWhileTheTransferWaited_CannotAcceptIt_ButCanSendItBack()
    {
        var tenant = await SeedAsync();

        try
        {
            var started = await StartAsync(tenant.AvcilarSeller, tenant.AvcilarKasaId, tenant.KadikoyKasaId, 60_000m);
            Assert.True(started.IsSuccess, started.IsFailure ? started.Error.Code : null);

            await using (var db = fixture.CreateContext())
            {
                await db
                    .Vaults.Where(v => v.Id == tenant.KadikoyKasaId)
                    .ExecuteUpdateAsync(set => set.SetProperty(v => v.IsActive, false));
            }

            var accepted = await ReviewAsync(tenant.KadikoySeller, started.Value, VaultTransferDecision.Approve);

            Assert.Equal(VaultErrors.Inactive.Code, accepted.Error.Code);
            Assert.Equal(VaultTransferStatus.Pending, await StatusOfAsync(started.Value));
            Assert.Equal(0m, await LiraInAsync(tenant.KadikoyKasaId));

            var refused = await ReviewAsync(tenant.KadikoySeller, started.Value, VaultTransferDecision.Reject);

            Assert.True(refused.IsSuccess, refused.IsFailure ? refused.Error.Code : null);
            Assert.Equal(100_000m, await LiraInAsync(tenant.AvcilarKasaId));
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task TheMenuBadge_CountsOnlyWhatTheUserMayAccept()
    {
        var tenant = await SeedAsync();

        try
        {
            var started = await StartAsync(tenant.AvcilarSeller, tenant.AvcilarKasaId, tenant.KadikoyKasaId, 60_000m);
            Assert.True(started.IsSuccess, started.IsFailure ? started.Error.Code : null);

            // Kadıköy works the target; Avcılar sent it and works only the source; the admin reaches both.
            Assert.Equal(1, await AwaitingAsync(tenant.KadikoySeller));
            Assert.Equal(0, await AwaitingAsync(tenant.AvcilarSeller));
            Assert.Equal(1, await AwaitingAsync(new FakeCurrentUser()));

            await ReviewAsync(tenant.KadikoySeller, started.Value, VaultTransferDecision.Reject);

            Assert.Equal(0, await AwaitingAsync(tenant.KadikoySeller));
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task TheList_NarrowsByEitherEnd_ByWhoStartedItAndByWhoDecidedIt()
    {
        var tenant = await SeedAsync();

        try
        {
            var first = await StartAsync(tenant.AvcilarSeller, tenant.AvcilarKasaId, tenant.KadikoyKasaId, 10m);
            var second = await StartAsync(tenant.AvcilarSeller, tenant.AvcilarKasaId, tenant.AvcilarVitrinId, 20m);
            await ReviewAsync(tenant.KadikoySeller, first.Value, VaultTransferDecision.Reject);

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
            var decider = tenant.KadikoySeller.UserId!.Value;

            async Task<int[]> Ids(GetVaultTransfersQuery query) =>
                [.. (await ListAsync(admin, query)).Select(t => t.Id).Order()];

            int[] both = [.. new[] { first.Value, second.Value }.Order()];

            Assert.Equal(both, await Ids(new GetVaultTransfersQuery()));
            Assert.Equal(both, await Ids(new GetVaultTransfersQuery { SourceVaultId = tenant.AvcilarKasaId }));
            Assert.Equal([first.Value], await Ids(new GetVaultTransfersQuery { TargetVaultId = tenant.KadikoyKasaId }));
            Assert.Equal(
                [second.Value],
                await Ids(new GetVaultTransfersQuery { TargetVaultId = tenant.AvcilarVitrinId })
            );
            Assert.Empty(await Ids(new GetVaultTransfersQuery { SourceVaultId = tenant.KadikoyKasaId }));

            Assert.Equal([second.Value], await Ids(new GetVaultTransfersQuery { InitiatedByUserIds = [102] }));
            Assert.Equal(both, await Ids(new GetVaultTransfersQuery { InitiatedByUserIds = [101, 102] }));

            // Only the refused one has a decider; naming one leaves the still-pending one out.
            Assert.Equal([first.Value], await Ids(new GetVaultTransfersQuery { ReviewedByUserIds = [decider] }));
            Assert.Empty(await Ids(new GetVaultTransfersQuery { ReviewedByUserIds = [999_999] }));

            // An empty selection is no filter, never "nobody".
            Assert.Equal(
                both,
                await Ids(new GetVaultTransfersQuery { InitiatedByUserIds = [], ReviewedByUserIds = [] })
            );
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task TheTransferList_NamesTheOtherStoresKasa_ButNotItsOtherDrawersOrTheAccounts()
    {
        var tenant = await SeedAsync();

        try
        {
            await using var db = fixture.CreateContext(tenant.AvcilarSeller);
            var options = (
                await new GetTransferVaultsQueryHandler(db, tenant.AvcilarSeller).Handle(
                    new GetTransferVaultsQuery(),
                    CancellationToken.None
                )
            ).Value;

            Assert.True(Assert.Single(options, o => o.Id == tenant.AvcilarKasaId).CanWork);
            Assert.Contains(options, o => o.Id == tenant.AvcilarVitrinId);

            // Named so it can be sent to — and not worked, so it is never offered as a source.
            var theirs = Assert.Single(options, o => o.Id == tenant.KadikoyKasaId);
            Assert.False(theirs.CanWork);
            Assert.True(theirs.IsStoreDefault);

            Assert.DoesNotContain(options, o => o.Id == tenant.KadikoyVitrinId);
            Assert.DoesNotContain(options, o => o.Id == tenant.BankId);
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task AnAdmin_SeesEveryVault_OnTheTransferList()
    {
        var tenant = await SeedAsync();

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
                new[]
                {
                    tenant.AvcilarKasaId,
                    tenant.AvcilarVitrinId,
                    tenant.KadikoyKasaId,
                    tenant.KadikoyVitrinId,
                    tenant.BankId,
                }.Order(),
                options.Select(o => o.Id).Order()
            );
            Assert.All(options, o => Assert.True(o.CanWork));
        }
        finally
        {
            await ClearAsync();
        }
    }

    // ── What each reader may do with a transfer ──────────────────────────────────────────────────────────────────
    //
    // The row and the dialog say it (CanReview, CanCancel), so the screen composes nothing. What they say is what
    // the two commands would answer: every case below is asked of the read first and of the command after.

    /// <summary>Whoever sent the transfer in these tests — an id of its own, since the two sellers share one account.</summary>
    private const int SenderId = 501;

    /// <summary>The seller <paramref name="userId"/>, standing where <paramref name="colleague"/> stands.</summary>
    private static FakeCurrentUser Beside(FakeCurrentUser colleague, int userId) =>
        new()
        {
            Role = colleague.Role,
            UserId = userId,
            StoreId = colleague.StoreId,
        };

    /// <summary>What the transfer's row and its dialog tell this user they may do — and the two must say the same.</summary>
    private async Task<(bool CanReview, bool CanCancel)> MayAsync(ICurrentUser user, int transferId)
    {
        var detail = await DetailAsync(user, transferId);
        Assert.True(detail.IsSuccess, detail.IsFailure ? detail.Error.Code : null);

        var listed = Assert.Single(await ListAsync(user, new GetVaultTransfersQuery()), t => t.Id == transferId);
        Assert.Equal((detail.Value.CanReview, detail.Value.CanCancel), (listed.CanReview, listed.CanCancel));

        return (detail.Value.CanReview, detail.Value.CanCancel);
    }

    [RequiresDockerFact]
    public async Task APendingTransfer_TellsEachReaderWhatTheyMayDo_AndTheCommandsAnswerTheSame()
    {
        var tenant = await SeedAsync();

        try
        {
            var started = await StartAsync(tenant.AvcilarSeller, tenant.AvcilarKasaId, tenant.KadikoyKasaId, 60_000m);
            Assert.True(started.IsSuccess, started.IsFailure ? started.Error.Code : null);
            var id = started.Value;
            await StartedByAsync(id, SenderId);

            var sender = Beside(tenant.AvcilarSeller, SenderId);
            var sendersColleague = tenant.AvcilarSeller;
            var receiver = tenant.KadikoySeller;
            var senderStandingAtTheTarget = Beside(tenant.KadikoySeller, SenderId);
            var owner = new FakeCurrentUser();

            // Whoever sent it may take it back, and may not be the one who accepts it — not from the
            // source's side, where it is not theirs to receive, nor from the target's, where it would be.
            Assert.Equal((false, true), await MayAsync(sender, id));
            Assert.Equal((false, true), await MayAsync(senderStandingAtTheTarget, id));

            // Whoever works the receiving drawer decides it; it is not theirs to take back.
            Assert.Equal((true, false), await MayAsync(receiver, id));

            // A seller at the source who did not send it sees it, and has nothing to do with it.
            Assert.Equal((false, false), await MayAsync(sendersColleague, id));

            // An owner reaches every drawer and may overrule either side.
            Assert.Equal((true, true), await MayAsync(owner, id));

            // Someone who works neither drawer is not shown the transfer at all.
            var stranger = new FakeCurrentUser
            {
                Role = sender.Role,
                UserId = 777,
                StoreId = null,
            };
            Assert.Equal(VaultErrors.NotAssigned.Code, (await DetailAsync(stranger, id)).Error.Code);
            Assert.Empty(await ListAsync(stranger, new GetVaultTransfersQuery()));

            // What was not offered is refused, each by the refusal the rule names...
            var approve = VaultTransferDecision.Approve;
            Assert.Equal(VaultErrors.NotAssigned.Code, (await ReviewAsync(sender, id, approve)).Error.Code);
            Assert.Equal(
                VaultTransferErrors.SelfReview.Code,
                (await ReviewAsync(senderStandingAtTheTarget, id, approve)).Error.Code
            );
            Assert.Equal(VaultErrors.NotAssigned.Code, (await ReviewAsync(sendersColleague, id, approve)).Error.Code);
            Assert.Equal(VaultTransferErrors.NotInitiator.Code, (await CancelAsync(receiver, id)).Error.Code);
            Assert.Equal(VaultTransferErrors.NotInitiator.Code, (await CancelAsync(sendersColleague, id)).Error.Code);
            Assert.Equal(VaultTransferStatus.Pending, await StatusOfAsync(id));

            // ...and what was offered is done.
            var accepted = await ReviewAsync(receiver, id, approve);
            Assert.True(accepted.IsSuccess, accepted.IsFailure ? accepted.Error.Code : null);
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task TheSender_TakesBackWhatTheyWereToldTheyMay()
    {
        var tenant = await SeedAsync();

        try
        {
            var started = await StartAsync(tenant.AvcilarSeller, tenant.AvcilarKasaId, tenant.KadikoyKasaId, 60_000m);
            await StartedByAsync(started.Value, SenderId);
            var sender = Beside(tenant.AvcilarSeller, SenderId);

            Assert.True((await MayAsync(sender, started.Value)).CanCancel);

            var takenBack = await CancelAsync(sender, started.Value);

            Assert.True(takenBack.IsSuccess, takenBack.IsFailure ? takenBack.Error.Code : null);
            Assert.Equal(VaultTransferStatus.Cancelled, await StatusOfAsync(started.Value));
            Assert.Equal(100_000m, await LiraInAsync(tenant.AvcilarKasaId));
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task TakingATransferBack_TellsTheReceivingSide_AndNotTheSender()
    {
        var tenant = await SeedAsync();
        await using var db = fixture.CreateContext();
        var receiver = await db.Users.SingleAsync(u => u.Id == tenant.KadikoySeller.UserId);

        try
        {
            // The receiving side is everyone standing in the store whose kasa the transfer was headed for.
            receiver.StoreId = tenant.KadikoySeller.StoreId;
            await db.SaveChangesAsync();

            var started = await StartAsync(tenant.AvcilarSeller, tenant.AvcilarKasaId, tenant.KadikoyKasaId, 60_000m);
            await StartedByAsync(started.Value, SenderId);
            await db.Notifications.IgnoreQueryFilters().ExecuteDeleteAsync();

            var takenBack = await CancelAsync(Beside(tenant.AvcilarSeller, SenderId), started.Value);

            Assert.True(takenBack.IsSuccess, takenBack.IsFailure ? takenBack.Error.Code : null);
            var told = await db
                .Notifications.IgnoreQueryFilters()
                .Where(n => n.Type == NotificationType.VaultTransferCancelled && n.ReferenceId == started.Value)
                .Select(n => n.RecipientUserId)
                .ToListAsync();
            Assert.Equal([receiver.Id], told);
        }
        finally
        {
            receiver.StoreId = null;
            await db.SaveChangesAsync();
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task AnOwnerWhoSentItThemselves_MayStillAcceptIt()
    {
        var tenant = await SeedAsync();

        try
        {
            // A tenant with one person in it has to be able to accept its own.
            var owner = new FakeCurrentUser();
            var started = await StartAsync(owner, tenant.AvcilarKasaId, tenant.KadikoyKasaId, 60_000m);
            await StartedByAsync(started.Value, owner.UserId!.Value);

            Assert.Equal((true, true), await MayAsync(owner, started.Value));
            Assert.True((await ReviewAsync(owner, started.Value, VaultTransferDecision.Approve)).IsSuccess);
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task ADecidedTransfer_OffersNobodyAnything_WhicheverWayItWasDecided()
    {
        var tenant = await SeedAsync();

        try
        {
            var sender = Beside(tenant.AvcilarSeller, SenderId);
            var receiver = tenant.KadikoySeller;
            var owner = new FakeCurrentUser();

            async Task<int> PendingAsync()
            {
                var started = await StartAsync(tenant.AvcilarSeller, tenant.AvcilarKasaId, tenant.KadikoyKasaId, 10m);
                Assert.True(started.IsSuccess, started.IsFailure ? started.Error.Code : null);
                await StartedByAsync(started.Value, SenderId);
                return started.Value;
            }

            var approved = await PendingAsync();
            var rejected = await PendingAsync();
            var cancelled = await PendingAsync();

            Assert.True((await ReviewAsync(receiver, approved, VaultTransferDecision.Approve)).IsSuccess);
            Assert.True((await ReviewAsync(receiver, rejected, VaultTransferDecision.Reject)).IsSuccess);
            Assert.True((await CancelAsync(sender, cancelled)).IsSuccess);

            Assert.Equal(VaultTransferStatus.Approved, await StatusOfAsync(approved));
            Assert.Equal(VaultTransferStatus.Rejected, await StatusOfAsync(rejected));
            Assert.Equal(VaultTransferStatus.Cancelled, await StatusOfAsync(cancelled));

            foreach (var id in new[] { approved, rejected, cancelled })
            {
                foreach (var reader in new ICurrentUser[] { sender, receiver, owner })
                    Assert.Equal((false, false), await MayAsync(reader, id));

                // And the commands say the same of it, to the one who could have decided it a moment ago.
                Assert.Equal(
                    VaultTransferErrors.NotPending.Code,
                    (await ReviewAsync(owner, id, VaultTransferDecision.Approve)).Error.Code
                );
                Assert.Equal(VaultTransferErrors.NotPending.Code, (await CancelAsync(owner, id)).Error.Code);
            }
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task TheMenuBadge_CountsExactlyTheTransfersWhoseRowSaysTheReaderMayDecide()
    {
        var tenant = await SeedAsync();

        try
        {
            // One the sender cannot accept, one inside the store that nobody but an owner can, one already decided.
            var across = await StartAsync(tenant.AvcilarSeller, tenant.AvcilarKasaId, tenant.KadikoyKasaId, 10m);
            var inside = await StartAsync(tenant.AvcilarSeller, tenant.AvcilarKasaId, tenant.AvcilarVitrinId, 20m);
            var decided = await StartAsync(tenant.AvcilarSeller, tenant.AvcilarKasaId, tenant.KadikoyKasaId, 30m);
            foreach (var started in new[] { across, inside, decided })
                await StartedByAsync(started.Value, SenderId);
            await ReviewAsync(tenant.KadikoySeller, decided.Value, VaultTransferDecision.Reject);

            var readers = new ICurrentUser[]
            {
                Beside(tenant.AvcilarSeller, SenderId),
                Beside(tenant.KadikoySeller, SenderId),
                tenant.AvcilarSeller,
                tenant.KadikoySeller,
                new FakeCurrentUser(),
            };

            // The filter is the rule said once more, in SQL: it must keep the rows the rule says yes to, and no other.
            foreach (var reader in readers)
            {
                var offered = (await ListAsync(reader, new GetVaultTransfersQuery()))
                    .Where(t => t.CanReview)
                    .Select(t => t.Id);
                var counted = (await ListAsync(reader, new GetVaultTransfersQuery { AwaitingMyReview = true })).Select(
                    t => t.Id
                );

                Assert.Equal(offered.Order(), counted.Order());
            }

            // Not an empty agreement: the receiver is offered the one across, the owner both that are still open.
            Assert.Equal(1, await AwaitingAsync(tenant.KadikoySeller));
            Assert.Equal(2, await AwaitingAsync(new FakeCurrentUser()));
        }
        finally
        {
            await ClearAsync();
        }
    }
}
