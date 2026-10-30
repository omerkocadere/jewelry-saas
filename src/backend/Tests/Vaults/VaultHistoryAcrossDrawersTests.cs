using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Models;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Application.Vaults.GetVaultActors;
using KuyumSmart.Application.Vaults.GetVaultAssets;
using KuyumSmart.Application.Vaults.GetVaultTransactions;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using AppRoles = KuyumSmart.Domain.Common.Roles;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// The history of several drawers at once — "Tüm Kasalar" — and the rule for which drawers a reader
/// may see in it.
/// </summary>
/// <remarks>
/// <para>Two stores, lira only. <b>Avcılar</b> has its kasa and a showcase drawer, <b>Vitrin</b>, that
/// nobody is assigned to; <b>Kuyumcukent</b> has its kasa; and the tenant has a bank account. In order of
/// writing, which is also the order of the date:</para>
/// <list type="number">
/// <item><b>H1</b> Avcılar kasa, opening ₺1.000 (Ayşe).</item>
/// <item><b>H2</b> Kuyumcukent kasa, opening ₺500 (Mehmet).</item>
/// <item><b>H3</b> transfer T9, out of the Avcılar kasa: −₺100 — and <b>H4</b>, the same transfer in the
/// Kuyumcukent kasa, +₺100. Two blocks, one number, each the drawer's own side of it.</item>
/// <item><b>H5</b> Vitrin, opening ₺50.</item>
/// <item><b>H6</b> the bank account, deposit ₺7 (Zeynep) — never a kasa.</item>
/// </list>
/// <para>So the kasas hold ₺900, ₺600 and ₺50, and the bank ₺7. The things worth pinning: the lot is the
/// drawers the reader may work and no bank; a seller is held to their own store's kasa; the store
/// filter only narrows; each block's balance is its own drawer's; and another tenant sees nothing.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class VaultHistoryAcrossDrawersTests(SqlServerFixture fixture)
{
    private const int Tenant = 1;
    private const int Ayse = 11;
    private const int Mehmet = 12;
    private const int Zeynep = 13;

    private static readonly ValuableRef Lira = ValuableRef.Cash(SettlementUnit.TRY);

    private static DateTimeOffset At(int day, int hour) => new(2026, 9, day, hour, 0, 0, TimeSpan.Zero);

    private sealed record Seeded(
        int AvcilarStore,
        int KuyumcukentStore,
        int AvcilarKasa,
        int KuyumcukentKasa,
        int Vitrin,
        int Bank,
        IReadOnlyDictionary<string, int> Heads
    );

    private async Task<Seeded> SeedAsync()
    {
        await using var db = fixture.CreateContext();

        // The same order VaultTransactionPagingTests clears in: a store is held by what stands in it.
        await db.VaultMovements.ExecuteDeleteAsync();
        await db.VaultTransactions.ExecuteDeleteAsync();
        await db.VaultTransfers.ExecuteDeleteAsync();
        await db.SaleDocuments.ExecuteDeleteAsync();
        await db.Counterparties.ExecuteDeleteAsync();
        await db.Products.ExecuteDeleteAsync();
        await db.VaultBalances.ExecuteDeleteAsync();
        await db.Vaults.ExecuteDeleteAsync();
        await db.Categories.ExecuteDeleteAsync();
        await db.PriceScreens.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.Stores.ExecuteDeleteAsync();

        if (!await db.Tenants.AnyAsync())
        {
            db.Tenants.Add(new Tenant { Name = "Goldman" });
            await db.SaveChangesAsync();
        }

        var avcilar = new Store { TenantId = Tenant, Name = "Avcılar" };
        var kuyumcukent = new Store { TenantId = Tenant, Name = "Kuyumcukent" };
        db.Stores.AddRange(avcilar, kuyumcukent);
        await db.SaveChangesAsync();

        var avcilarKasa = Vault.OpenStoreDefault(avcilar, "Avcılar Kasası");
        var kuyumcukentKasa = Vault.OpenStoreDefault(kuyumcukent, "Kuyumcukent Kasası");
        var vitrin = Vault.OpenDrawer("Vitrin", avcilar.Id);
        var bank = Vault.OpenBankAccount("Garanti", SettlementUnit.TRY);

        foreach (var vault in new[] { avcilarKasa, kuyumcukentKasa, vitrin, bank })
            vault.TenantId = Tenant;

        db.Vaults.AddRange(avcilarKasa, kuyumcukentKasa, vitrin, bank);
        await db.SaveChangesAsync();

        var balances = new Dictionary<int, VaultBalance>();
        var heads = new Dictionary<string, int>();

        async Task WriteAsync(
            string name,
            Vault vault,
            VaultSourceKind source,
            int? sourceId,
            VaultMovementType type,
            decimal quantity,
            DateTimeOffset at,
            int actor,
            string who
        )
        {
            var header = VaultTransaction.Open(vault.Id, source, sourceId, at);
            header.TenantId = Tenant;
            db.VaultTransactions.Add(header);
            await db.SaveChangesAsync();

            var movement = VaultMovement.Create(header, Lira, quantity, type, new VaultMovementContext(at, actor, who));
            movement.TenantId = Tenant;

            if (!balances.TryGetValue(vault.Id, out var balance))
            {
                balance = VaultBalance.Open(vault.Id, Lira);
                balance.TenantId = Tenant;
                balances[vault.Id] = balance;
            }

            Assert.True(balance.TryApply(movement));
            db.VaultMovements.Add(movement);
            await db.SaveChangesAsync();
            heads[name] = header.Id;
        }

        await WriteAsync(
            "H1",
            avcilarKasa,
            VaultSourceKind.Manual,
            null,
            VaultMovementType.OpeningBalance,
            1_000m,
            At(1, 10),
            Ayse,
            "Ayşe"
        );
        await WriteAsync(
            "H2",
            kuyumcukentKasa,
            VaultSourceKind.Manual,
            null,
            VaultMovementType.OpeningBalance,
            500m,
            At(1, 11),
            Mehmet,
            "Mehmet"
        );
        await WriteAsync(
            "H3",
            avcilarKasa,
            VaultSourceKind.VaultTransfer,
            9,
            VaultMovementType.TransferOut,
            100m,
            At(2, 9),
            Ayse,
            "Ayşe"
        );
        await WriteAsync(
            "H4",
            kuyumcukentKasa,
            VaultSourceKind.VaultTransfer,
            9,
            VaultMovementType.TransferIn,
            100m,
            At(2, 9),
            Ayse,
            "Ayşe"
        );
        await WriteAsync(
            "H5",
            vitrin,
            VaultSourceKind.Manual,
            null,
            VaultMovementType.OpeningBalance,
            50m,
            At(2, 10),
            Ayse,
            "Ayşe"
        );
        await WriteAsync(
            "H6",
            bank,
            VaultSourceKind.Manual,
            null,
            VaultMovementType.Deposit,
            7m,
            At(2, 11),
            Zeynep,
            "Zeynep"
        );

        db.VaultBalances.AddRange(balances.Values);
        await db.SaveChangesAsync();

        return new Seeded(avcilar.Id, kuyumcukent.Id, avcilarKasa.Id, kuyumcukentKasa.Id, vitrin.Id, bank.Id, heads);
    }

    /// <summary>A seller of Avcılar: store-bound, assigned to nothing, so the store's own kasa is all they work.</summary>
    private static FakeCurrentUser SellerOf(int storeId) => new() { Role = AppRoles.StoreStaff, StoreId = storeId };

    private async Task<Result<PaginatedList<VaultTransactionDto>>> ReadAsync(
        GetVaultTransactionsQuery query,
        ICurrentUser? user = null
    )
    {
        user ??= new FakeCurrentUser();

        await using var context = fixture.CreateContext(user);

        return await new GetVaultTransactionsQueryHandler(context, user).Handle(query, CancellationToken.None);
    }

    private static string[] Names(Seeded seeded, IEnumerable<VaultTransactionDto> items) =>
        [.. items.Select(t => seeded.Heads.Single(h => h.Value == t.Id).Key)];

    private static decimal LiraAfter(VaultTransactionDto transaction) =>
        Assert.Single(transaction.BalancesAfter, b => b.Asset.AssetKey == ValuableRefDto.From(Lira).AssetKey).Quantity;

    // ── With no server ──────────────────────────────────────────────────────────

    [Fact]
    public void TheHistoryOfSeveralDrawers_IsStillARangeOfHeaders_NeverAGroupOfMovements()
    {
        using var context = ModelOnlyContext.Create();

        var sql = GetVaultTransactionsQueryHandler
            .Heads(context, new GetVaultTransactionsQuery(), [3, 5, 8])
            .Skip(20)
            .Take(10)
            .ToQueryString();

        Assert.Contains("FROM [VaultTransactions]", sql);
        Assert.Matches(@"\[VaultId\] IN \(", sql);
        Assert.DoesNotContain("[VaultMovements]", sql);
        Assert.DoesNotContain("GROUP BY", sql);
        Assert.Matches(@"ORDER BY \[(\w+)\]\.\[OccurredAt\] DESC, \[\1\]\.\[Id\] DESC", sql);
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(-3, null)]
    [InlineData(null, 0)]
    [InlineData(null, -1)]
    public void AScopeNamingNothingThereIs_IsRefused(int? vaultId, int? storeId)
    {
        var validator = new GetVaultTransactionsQueryValidator(new FakeLocalizer());

        var result = validator.Validate(new GetVaultTransactionsQuery { VaultId = vaultId, StoreId = storeId });

        Assert.False(result.IsValid);
    }

    [Fact]
    public void NoScopeAtAll_IsValid_ItIsTheDefault()
    {
        var validator = new GetVaultTransactionsQueryValidator(new FakeLocalizer());

        Assert.True(validator.Validate(new GetVaultTransactionsQuery()).IsValid);
    }

    // ── Against a real server ───────────────────────────────────────────────────

    [RequiresDockerFact]
    public async Task WithNoVaultNamed_AnAdminReadsEveryDrawer_AndNeverTheBank()
    {
        var seeded = await SeedAsync();

        var result = await ReadAsync(new GetVaultTransactionsQuery { PageSize = 50 });

        Assert.True(result.IsSuccess);
        // Newest first; the two blocks of the transfer share a second, so the one written later is first.
        Assert.Equal(["H5", "H4", "H3", "H2", "H1"], Names(seeded, result.Value.Items));
        Assert.Equal(5, result.Value.TotalCount);
    }

    [RequiresDockerFact]
    public async Task EachBlock_SaysWhichDrawerItIsOf()
    {
        var seeded = await SeedAsync();

        var result = await ReadAsync(new GetVaultTransactionsQuery { PageSize = 50 });

        var byHead = result.Value.Items.ToDictionary(t => seeded.Heads.Single(h => h.Value == t.Id).Key);

        Assert.Equal((seeded.AvcilarKasa, "Avcılar Kasası"), (byHead["H1"].VaultId, byHead["H1"].VaultName));
        Assert.Equal((seeded.KuyumcukentKasa, "Kuyumcukent Kasası"), (byHead["H4"].VaultId, byHead["H4"].VaultName));
        Assert.Equal((seeded.Vitrin, "Vitrin"), (byHead["H5"].VaultId, byHead["H5"].VaultName));
    }

    [RequiresDockerFact]
    public async Task ATransfer_IsTwoBlocksWithOneNumber_EachWithItsOwnDrawersBalance()
    {
        var seeded = await SeedAsync();

        var result = await ReadAsync(new GetVaultTransactionsQuery { PageSize = 50 });

        var byHead = result.Value.Items.ToDictionary(t => seeded.Heads.Single(h => h.Value == t.Id).Key);

        Assert.Equal("T9", byHead["H3"].Number);
        Assert.Equal("T9", byHead["H4"].Number);
        // Out of Avcılar: 1.000 − 100. Into Kuyumcukent: 500 + 100. Never the tenant's figure, never one
        // drawer's counted in the other's.
        Assert.Equal(900m, LiraAfter(byHead["H3"]));
        Assert.Equal(600m, LiraAfter(byHead["H4"]));
        Assert.Equal(1_000m, LiraAfter(byHead["H1"]));
        Assert.Equal(500m, LiraAfter(byHead["H2"]));
        Assert.Equal(50m, LiraAfter(byHead["H5"]));
    }

    [RequiresDockerFact]
    public async Task AStore_NarrowsToItsDrawers()
    {
        var seeded = await SeedAsync();

        var avcilar = await ReadAsync(new GetVaultTransactionsQuery { StoreId = seeded.AvcilarStore, PageSize = 50 });
        var kuyumcukent = await ReadAsync(
            new GetVaultTransactionsQuery { StoreId = seeded.KuyumcukentStore, PageSize = 50 }
        );

        Assert.Equal(["H5", "H3", "H1"], Names(seeded, avcilar.Value.Items));
        Assert.Equal(["H4", "H2"], Names(seeded, kuyumcukent.Value.Items));
    }

    [RequiresDockerFact]
    public async Task AVaultByItself_IsTheOldSingleDrawerHistory_BankAccountIncluded()
    {
        var seeded = await SeedAsync();

        var kasa = await ReadAsync(new GetVaultTransactionsQuery { VaultId = seeded.AvcilarKasa, PageSize = 50 });
        var bank = await ReadAsync(new GetVaultTransactionsQuery { VaultId = seeded.Bank, PageSize = 50 });

        Assert.Equal(["H3", "H1"], Names(seeded, kasa.Value.Items));
        // Named by id, a bank account is readable: its own screen asks exactly this.
        Assert.Equal(["H6"], Names(seeded, bank.Value.Items));
    }

    [RequiresDockerFact]
    public async Task AStoreBesideAVault_OnlyNarrows_TheVaultMustStandInIt()
    {
        var seeded = await SeedAsync();

        var inIt = await ReadAsync(
            new GetVaultTransactionsQuery
            {
                VaultId = seeded.AvcilarKasa,
                StoreId = seeded.AvcilarStore,
                PageSize = 50,
            }
        );
        var notInIt = await ReadAsync(
            new GetVaultTransactionsQuery
            {
                VaultId = seeded.AvcilarKasa,
                StoreId = seeded.KuyumcukentStore,
                PageSize = 50,
            }
        );

        Assert.Equal(["H3", "H1"], Names(seeded, inIt.Value.Items));
        Assert.True(notInIt.IsSuccess);
        Assert.Empty(notInIt.Value.Items);
    }

    [RequiresDockerFact]
    public async Task ASeller_ReadsOnlyTheDrawersTheyWork_NeverTheNextBranchesOrTheShowcase()
    {
        var seeded = await SeedAsync();

        // Avcılar's seller: the store's kasa, and nothing else — Vitrin is a drawer nobody is assigned to.
        var result = await ReadAsync(new GetVaultTransactionsQuery { PageSize = 50 }, SellerOf(seeded.AvcilarStore));

        Assert.True(result.IsSuccess);
        Assert.Equal(["H3", "H1"], Names(seeded, result.Value.Items));
        Assert.Equal(2, result.Value.TotalCount);
    }

    [RequiresDockerFact]
    public async Task ASeller_NamingAnotherStoresDrawer_IsRefused_AsForOneDrawerAlways()
    {
        var seeded = await SeedAsync();

        var result = await ReadAsync(
            new GetVaultTransactionsQuery { VaultId = seeded.KuyumcukentKasa },
            SellerOf(seeded.AvcilarStore)
        );

        Assert.True(result.IsFailure);
        Assert.Equal(VaultErrors.NotAssigned, result.Error);
    }

    [RequiresDockerFact]
    public async Task ASeller_NamingAnotherStore_ReadsNothing_NotAnError()
    {
        var seeded = await SeedAsync();

        var result = await ReadAsync(
            new GetVaultTransactionsQuery { StoreId = seeded.KuyumcukentStore },
            SellerOf(seeded.AvcilarStore)
        );

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value.Items);
        Assert.Equal(0, result.Value.TotalCount);
    }

    [RequiresDockerFact]
    public async Task AnotherTenant_SeesNoneOfIt()
    {
        await SeedAsync();

        var result = await ReadAsync(
            new GetVaultTransactionsQuery { PageSize = 50 },
            FakeCurrentUser.OnTenant(Tenant + 1)
        );

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value.Items);
    }

    [RequiresDockerFact]
    public async Task PagingAcrossDrawers_NeitherLosesNorRepeatsABlock_AndKeepsItsBalances()
    {
        var seeded = await SeedAsync();

        var whole = await ReadAsync(new GetVaultTransactionsQuery { PageSize = 50 });
        var paged = new List<VaultTransactionDto>();

        for (var pageNumber = 1; pageNumber <= 3; pageNumber++)
        {
            var page = await ReadAsync(new GetVaultTransactionsQuery { PageNumber = pageNumber, PageSize = 2 });
            paged.AddRange(page.Value.Items);
        }

        Assert.Equal(Names(seeded, whole.Value.Items), Names(seeded, paged));
        Assert.Equal(whole.Value.Items.Select(LiraAfter), paged.Select(LiraAfter));
    }

    [RequiresDockerFact]
    public async Task ThePeoplePicker_ListsWhoWroteOnTheCoveredDrawers_OnceEach()
    {
        var seeded = await SeedAsync();

        await using var context = fixture.CreateContext();
        var user = new FakeCurrentUser();
        var handler = new GetVaultActorsQueryHandler(context, user);

        var all = await handler.Handle(new GetVaultActorsQuery(), CancellationToken.None);
        var kuyumcukent = await handler.Handle(
            new GetVaultActorsQuery(StoreId: seeded.KuyumcukentStore),
            CancellationToken.None
        );

        // Ayşe wrote on three drawers and is still one person; Zeynep wrote only at the bank, which is
        // not a kasa, so she is not among them.
        Assert.Equal(["Ayşe", "Mehmet"], all.Value.Select(p => p.FullName));
        Assert.Equal(["Ayşe", "Mehmet"], kuyumcukent.Value.Select(p => p.FullName));

        var avcilar = await handler.Handle(
            new GetVaultActorsQuery(StoreId: seeded.AvcilarStore),
            CancellationToken.None
        );

        Assert.Equal(["Ayşe"], avcilar.Value.Select(p => p.FullName));

        // Named by id, the bank account is read: its own screen asks exactly this.
        var bank = await handler.Handle(new GetVaultActorsQuery(VaultId: seeded.Bank), CancellationToken.None);

        Assert.Equal(["Zeynep"], bank.Value.Select(p => p.FullName));
    }

    [RequiresDockerFact]
    public async Task TheValuablePicker_SumsWhatTheCoveredDrawersHold_AndLeavesTheBankOut()
    {
        var seeded = await SeedAsync();

        await using var context = fixture.CreateContext();
        var user = new FakeCurrentUser();
        var handler = new GetVaultAssetsQueryHandler(context, user);

        var all = await handler.Handle(new GetVaultAssetsQuery(), CancellationToken.None);
        var kuyumcukent = await handler.Handle(
            new GetVaultAssetsQuery(StoreId: seeded.KuyumcukentStore),
            CancellationToken.None
        );
        var bank = await handler.Handle(new GetVaultAssetsQuery(VaultId: seeded.Bank), CancellationToken.None);

        // 900 + 600 + 50 in the kasas together; the bank's 7 is not among them.
        Assert.Equal(1_550m, Assert.Single(all.Value).Quantity);
        Assert.Equal(600m, Assert.Single(kuyumcukent.Value).Quantity);
        Assert.Equal(7m, Assert.Single(bank.Value).Quantity);
    }

    [RequiresDockerFact]
    public async Task ASeller_ReadsPickersOfTheirOwnDrawersOnly()
    {
        var seeded = await SeedAsync();

        var user = SellerOf(seeded.AvcilarStore);
        await using var context = fixture.CreateContext(user);

        var assets = await new GetVaultAssetsQueryHandler(context, user).Handle(
            new GetVaultAssetsQuery(),
            CancellationToken.None
        );
        var actors = await new GetVaultActorsQueryHandler(context, user).Handle(
            new GetVaultActorsQuery(),
            CancellationToken.None
        );

        // Only the Avcılar kasa's 900 — not the showcase's 50, nor Kuyumcukent's 600.
        Assert.Equal(900m, Assert.Single(assets.Value).Quantity);
        Assert.Equal(["Ayşe"], actors.Value.Select(p => p.FullName));
    }
}
