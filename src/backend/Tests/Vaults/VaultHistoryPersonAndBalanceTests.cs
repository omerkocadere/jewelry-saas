using System.Text.RegularExpressions;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Models;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Application.Vaults.GetVaultActors;
using KuyumSmart.Application.Vaults.GetVaultTransactions;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// The history's person filter, its picker, and the "bakiye" — what the drawer held right after each
/// transaction.
/// </summary>
/// <remarks>
/// <para>One drawer, Kasa, lira only, five hand-typed entries — written in the order E1, E2, E3, E4, E5,
/// dated in a different one:
/// <list type="bullet">
/// <item><b>E1</b> 13 Sept 10:00, Ayşe: opening ₺50.000.</item>
/// <item><b>E2</b> 13 Sept 12:00, Mehmet: deposit ₺10.000.</item>
/// <item><b>E3</b> 14 Sept 10:00, Ayşe: expense ₺500.</item>
/// <item><b>E4</b> 13 Sept 11:00, Mehmet — typed fourth, dated between E1 and E2: deposit ₺1.000.</item>
/// <item><b>E5</b> 15 Sept 09:00, Ayşe — a deposit of ₺100 and its taking back, in the same second: two
/// lines of one block.</item>
/// </list>
/// By date the lira reads 50.000, 51.000, 61.000, 60.500, then E5's 60.600 and back to 60.500; the drawer
/// holds ₺60.500. A balance counted in the order of writing would put E4 after E3 and say 61.500 after
/// it, which is the mistake the date order exists to prevent. E5 is read line by line, so the debit and
/// the return each say what the drawer held right after them — not one figure for the whole block. Mehmet later changed his name on the account, so the picker must label him
/// by his latest movement.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class VaultHistoryPersonAndBalanceTests(SqlServerFixture fixture)
{
    private const int Tenant = 1;
    private const int Ayse = 11;
    private const int Mehmet = 12;

    private static readonly ValuableRef Lira = ValuableRef.Cash(SettlementUnit.TRY);

    private static DateTimeOffset At(int day, int hour) => new(2026, 9, day, hour, 0, 0, TimeSpan.Zero);

    private sealed record Seeded(int VaultId, IReadOnlyDictionary<string, int> Ids);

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

        var store = new Store { TenantId = Tenant, Name = "Avcılar" };
        db.Stores.Add(store);
        await db.SaveChangesAsync();

        var kasa = Vault.OpenDrawer("Kasa", store.Id);
        kasa.TenantId = Tenant;
        db.Vaults.Add(kasa);
        await db.SaveChangesAsync();

        // Written in this order, so the ids follow it: E4 is the last header and the last movement.
        var entries = new (
            string Name,
            DateTimeOffset At,
            VaultMovementType Type,
            decimal Quantity,
            int Actor,
            string Who
        )[]
        {
            ("E1", At(13, 10), VaultMovementType.OpeningBalance, 50_000m, Ayse, "Ayşe"),
            ("E2", At(13, 12), VaultMovementType.Deposit, 10_000m, Mehmet, "Mehmet"),
            ("E3", At(14, 10), VaultMovementType.Expense, 500m, Ayse, "Ayşe"),
            ("E4", At(13, 11), VaultMovementType.Deposit, 1_000m, Mehmet, "Mehmet Demir"),
        };

        var balance = VaultBalance.Open(kasa.Id, Lira);
        balance.TenantId = Tenant;
        var ids = new Dictionary<string, int>();

        foreach (var entry in entries)
        {
            var header = VaultTransaction.Open(kasa.Id, VaultSourceKind.Manual, sourceId: null, entry.At);
            header.TenantId = Tenant;
            db.VaultTransactions.Add(header);
            await db.SaveChangesAsync();

            var movement = VaultMovement.Create(
                header,
                Lira,
                entry.Quantity,
                entry.Type,
                new VaultMovementContext(entry.At, entry.Actor, entry.Who)
            );
            movement.TenantId = Tenant;
            Assert.True(balance.TryApply(movement));
            db.VaultMovements.Add(movement);
            await db.SaveChangesAsync();

            ids[entry.Name] = header.Id;
        }

        // E5: typed and taken back at once, so the block holds the deposit and its return.
        var taken = VaultTransaction.Open(kasa.Id, VaultSourceKind.Manual, sourceId: null, At(15, 9));
        taken.TenantId = Tenant;
        db.VaultTransactions.Add(taken);
        await db.SaveChangesAsync();

        var context = new VaultMovementContext(At(15, 9), Ayse, "Ayşe");
        var typed = VaultMovement.Create(taken, Lira, 100m, VaultMovementType.Deposit, context);
        typed.TenantId = Tenant;
        Assert.True(balance.TryApply(typed));
        db.VaultMovements.Add(typed);
        await db.SaveChangesAsync();

        var returned = typed.Reverse(context);
        returned.TenantId = Tenant;
        Assert.True(balance.TryApply(returned));
        db.VaultMovements.Add(returned);
        await db.SaveChangesAsync();
        ids["E5"] = taken.Id;

        db.VaultBalances.Add(balance);
        await db.SaveChangesAsync();

        return new Seeded(kasa.Id, ids);
    }

    private async Task<PaginatedList<VaultTransactionDto>> ReadAsync(GetVaultTransactionsQuery query)
    {
        var user = new FakeCurrentUser();

        await using var context = fixture.CreateContext(user);

        var result = await new GetVaultTransactionsQueryHandler(context, user).Handle(query, CancellationToken.None);

        Assert.True(result.IsSuccess);
        return result.Value;
    }

    private static decimal[] LiraAfter(VaultTransactionDto transaction) =>
        [
            .. transaction
                .BalancesAfter.Where(b => b.Asset.AssetKey == ValuableRefDto.From(Lira).AssetKey)
                .Select(b => b.Quantity),
        ];

    private static Dictionary<string, decimal[]> BalancesByName(Seeded seeded, IEnumerable<VaultTransactionDto> page) =>
        page.ToDictionary(t => seeded.Ids.Single(e => e.Value == t.Id).Key, LiraAfter);

    // ── What the queries become, with no server ─────────────────────────────────

    [Fact]
    public void TheBalanceRead_IsOneStatement_ForEveryValuableOnThePage_WithTheDrawersBalanceInIt()
    {
        List<string> warnings = [];
        using var context = ModelOnlyContext.Create(o =>
            o.LogTo(warnings.Add, [Microsoft.EntityFrameworkCore.Diagnostics.SqlServerEventId.DecimalTypeDefaultWarning])
        );

        var sql = VaultBalancesAfter.Read(context, [1, 2, 9]).ToQueryString();

        // However many drawers and valuables the page shows: the ids travel as one parameter, the drawer's
        // balance is joined in the same statement as the movements counted back from it, and the sum
        // after each line is a window over one walk of each valuable — never a round trip per valuable,
        // nor a correlated sum per line.
        Assert.Single(Regex.Matches(sql, @"OPENJSON\(@\w+\)"));
        Assert.Single(Regex.Matches(sql, @"\[VaultBalances\]"));
        Assert.Equal(2, Regex.Matches(sql, @"SUM\(\[l\]\.\[Quantity\]\) OVER \(").Count);
        Assert.Contains("ROWS UNBOUNDED PRECEDING", sql);
        Assert.DoesNotContain("SELECT COALESCE(SUM", sql);
        // The lines the filter hides are summed, never returned: only the page's own come back.
        Assert.Matches(@"WHERE \[Id\] IN \(SELECT \[Id\] FROM \[Shown\]\)\s*$", sql);
        Assert.Empty(warnings);
    }

    [Fact]
    public void AFilterOnAPerson_IsASemiJoinOntoTheMovements_ThroughTheirOwnIndexColumns()
    {
        using var context = ModelOnlyContext.Create();

        var sql = GetVaultTransactionsQueryHandler
            .Heads(context, new GetVaultTransactionsQuery { VaultId = 5, ActorId = 12 }, [5])
            .ToQueryString();

        Assert.Matches(@"\[ActorId\] = @", sql);
        Assert.Contains("[VaultMovements]", sql);
        // Narrowed by what moved: a header's own time does not find a transaction by a person.
        Assert.DoesNotContain("UNION", sql);
    }

    [Fact]
    public void ThePersonPicker_IsOneGroupedPass_LabelledByTheLatestName()
    {
        using var context = ModelOnlyContext.Create();

        var sql = GetVaultActorsQueryHandler.Actors(context, [5]).ToQueryString();

        Assert.Contains("GROUP BY", sql);
        Assert.Contains("[ActorId] IS NOT NULL", sql);
    }

    // ── Against a real server ───────────────────────────────────────────────────

    [RequiresDockerFact]
    public async Task EachTransactionCarriesWhatTheDrawerHeldRightAfterIt_InTheOrderOfTheDate()
    {
        var seeded = await SeedAsync();

        var page = await ReadAsync(new GetVaultTransactionsQuery { VaultId = seeded.VaultId, PageSize = 50 });

        Assert.Equal(
            new Dictionary<string, decimal[]>
            {
                ["E1"] = [50_000m],
                ["E4"] = [51_000m],
                ["E2"] = [61_000m],
                ["E3"] = [60_500m],
                // The deposit, then its return: the drawer goes up and back down inside one block.
                ["E5"] = [60_600m, 60_500m],
            },
            BalancesByName(seeded, page.Items)
        );
    }

    [RequiresDockerFact]
    public async Task ACancelledEntry_IsReadLineByLine_TheDebitAndThenTheReturn()
    {
        var seeded = await SeedAsync();

        var page = await ReadAsync(new GetVaultTransactionsQuery { VaultId = seeded.VaultId, PageSize = 50 });
        var block = page.Items.Single(t => t.Id == seeded.Ids["E5"]);

        // Each line is found by its own leg, and the two lines are not one figure.
        Assert.Equal(2, block.BalancesAfter.Count);
        Assert.All(block.BalancesAfter, b => Assert.NotNull(b.LegId));
        Assert.Equal(block.Legs.Select(l => l.Id).Order(), block.BalancesAfter.Select(b => b.LegId!).Order());
        Assert.Equal([60_600m, 60_500m], block.BalancesAfter.Select(b => b.Quantity));
    }

    [RequiresDockerFact]
    public async Task TheBalanceOfATransaction_IsTheSameOnWhicheverPageItFallsOn()
    {
        var seeded = await SeedAsync();
        var whole = BalancesByName(
            seeded,
            (await ReadAsync(new GetVaultTransactionsQuery { VaultId = seeded.VaultId, PageSize = 50 })).Items
        );

        var paged = new Dictionary<string, decimal[]>();

        for (var pageNumber = 1; pageNumber <= 5; pageNumber++)
        {
            var page = await ReadAsync(
                new GetVaultTransactionsQuery
                {
                    VaultId = seeded.VaultId,
                    PageNumber = pageNumber,
                    PageSize = 1,
                }
            );

            foreach (var (name, balance) in BalancesByName(seeded, page.Items))
                paged[name] = balance;
        }

        Assert.Equal(whole, paged);
    }

    [RequiresDockerFact]
    public async Task TheBalance_IsTheDrawersOwn_WhateverTheFilterHidesFromTheList()
    {
        var seeded = await SeedAsync();

        // Only Mehmet's two entries are listed; the balance after each still counts Ayşe's.
        var page = await ReadAsync(
            new GetVaultTransactionsQuery
            {
                VaultId = seeded.VaultId,
                ActorId = Mehmet,
                PageSize = 50,
            }
        );

        Assert.Equal(
            new Dictionary<string, decimal[]> { ["E4"] = [51_000m], ["E2"] = [61_000m] },
            BalancesByName(seeded, page.Items)
        );
    }

    [RequiresDockerFact]
    public async Task TheBalance_CountsTheLinesTheFilterHides_BetweenTheOnesItShows()
    {
        var seeded = await SeedAsync();

        // Only Ayşe's entries are listed, and Mehmet's two lie between her first and her second: the
        // balance after her opening must not have them in it, and the one after her expense must.
        var page = await ReadAsync(
            new GetVaultTransactionsQuery
            {
                VaultId = seeded.VaultId,
                ActorId = Ayse,
                PageSize = 50,
            }
        );

        Assert.Equal(
            new Dictionary<string, decimal[]>
            {
                ["E1"] = [50_000m],
                ["E3"] = [60_500m],
                ["E5"] = [60_600m, 60_500m],
            },
            BalancesByName(seeded, page.Items)
        );
    }

    [RequiresDockerFact]
    public async Task APageOfOldLines_IsCountedBackOverEverythingWrittenSince_WithoutShowingIt()
    {
        var seeded = await SeedAsync();

        // Oldest first, two to a page: the first page ends at E4, and E2, E3 and E5's two lines were all
        // written after it — none of them on the page, all of them in the sum the page is counted from.
        var page = await ReadAsync(
            new GetVaultTransactionsQuery
            {
                VaultId = seeded.VaultId,
                OrderBy = GetVaultTransactionsQuery.OldestFirst,
                PageNumber = 1,
                PageSize = 2,
            }
        );

        Assert.Equal(
            new Dictionary<string, decimal[]> { ["E1"] = [50_000m], ["E4"] = [51_000m] },
            BalancesByName(seeded, page.Items)
        );
    }

    [RequiresDockerFact]
    public async Task APersonFilter_SelectsTheTransactionsThatPersonRecorded_Whole()
    {
        var seeded = await SeedAsync();

        var ayse = await ReadAsync(
            new GetVaultTransactionsQuery
            {
                VaultId = seeded.VaultId,
                ActorId = Ayse,
                PageSize = 50,
            }
        );

        Assert.Equal(3, ayse.TotalCount);
        Assert.Equal(["E5", "E3", "E1"], ayse.Items.Select(t => seeded.Ids.Single(e => e.Value == t.Id).Key));

        var nobody = await ReadAsync(
            new GetVaultTransactionsQuery
            {
                VaultId = seeded.VaultId,
                ActorId = 999,
                PageSize = 50,
            }
        );

        Assert.Empty(nobody.Items);
    }

    [RequiresDockerFact]
    public async Task ThePicker_ListsEveryoneTheLedgerNames_ByTheirLatestName()
    {
        var seeded = await SeedAsync();
        var user = new FakeCurrentUser();

        await using var context = fixture.CreateContext(user);
        var result = await new GetVaultActorsQueryHandler(context, user).Handle(
            new GetVaultActorsQuery(seeded.VaultId),
            CancellationToken.None
        );

        Assert.True(result.IsSuccess);
        // Mehmet's latest movement by writing order is E4, "Mehmet Demir"; by date it is E2, "Mehmet".
        // The picker labels by the latest date, so a rename typed later for an earlier day does not win.
        Assert.Equal([new VaultActorOptionDto(Ayse, "Ayşe"), new VaultActorOptionDto(Mehmet, "Mehmet")], result.Value);
    }
}
