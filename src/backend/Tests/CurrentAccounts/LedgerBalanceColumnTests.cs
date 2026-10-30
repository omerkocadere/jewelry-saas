using KuyumSmart.Application.CurrentAccounts.Common;
using KuyumSmart.Application.CurrentAccounts.GetEntries;
using KuyumSmart.Application.Sales.Invoicing.Common;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.CurrentAccounts;

/// <summary>
/// The "Bakiye" column of a customer's ledger: beside every movement, where the account stood right after it.
/// </summary>
/// <remarks>
/// <para><b>What the figures have to be is said here without the handler's arithmetic</b>: every movement of
/// the account, in the order the ledger is read — when it happened, then the order it was written in — summed
/// as it goes, one register at a time. The handler reaches the same figure from the other end, counting back
/// from the balance the account holds now, and each page of it has to land on this.</para>
///
/// <para><b>Against a real server</b>: the seed is a balance row and one sum, and what is in doubt is the
/// range that sum covers — an entry typed today for last week, two written in the same instant.</para>
///
/// <para>Ayşe Yılmaz's account: lira and has, eight movements over a fortnight. One was typed on the 14th and
/// dated the 3rd, so it was written last and is read third; two share an instant.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class LedgerBalanceColumnTests(SqlServerFixture fixture) : IAsyncLifetime
{
    private static readonly DateTimeOffset October = new(2026, 10, 1, 9, 0, 0, TimeSpan.Zero);

    /// <summary>A tenant of its own, so the server's other accounts are not in the way.</summary>
    private readonly FakeCurrentUser _owner = FakeCurrentUser.ATenant();

    private int _cardId;
    private int _accountId;

    public async Task InitializeAsync()
    {
        await using var db = fixture.CreateContext(_owner);

        var card = new Counterparty { FullName = "Ayşe Yılmaz", Type = CounterpartyType.Individual };
        db.Counterparties.Add(card);
        await db.SaveChangesAsync();

        var account = CurrentAccount.Open(card.Id);
        db.CurrentAccounts.Add(account);
        await db.SaveChangesAsync();

        (_cardId, _accountId) = (card.Id, account.Id);

        await PostAsync(SettlementUnit.TRY, CurrentAccountEntryType.Sale, 12_500.50m, day: 1);
        await PostAsync(SettlementUnit.PureGoldGram, CurrentAccountEntryType.Sale, 7.25m, day: 2);
        await PostAsync(SettlementUnit.TRY, CurrentAccountEntryType.Collection, 4_000m, day: 5);

        // Two in one instant: the order they were written in is all that tells them apart.
        await PostAsync(SettlementUnit.TRY, CurrentAccountEntryType.Sale, 900m, day: 8);
        await PostAsync(SettlementUnit.TRY, CurrentAccountEntryType.Collection, 900m, day: 8);

        await PostAsync(SettlementUnit.PureGoldGram, CurrentAccountEntryType.Collection, 2.5m, day: 10);
        await PostAsync(
            SettlementUnit.TRY,
            CurrentAccountEntryType.Adjustment,
            75.25m,
            day: 12,
            LedgerDirection.Credit
        );

        // Typed on the 14th for the 3rd: written last, read between the 2nd and the 5th.
        await PostAsync(SettlementUnit.TRY, CurrentAccountEntryType.Sale, 300m, day: 3);
    }

    public async Task DisposeAsync()
    {
        await using var db = fixture.CreateContext(_owner);

        await db.CurrentAccountEntries.Where(e => e.CurrentAccountId == _accountId).ExecuteDeleteAsync();
        await db.CurrentAccountBalances.Where(b => b.CurrentAccountId == _accountId).ExecuteDeleteAsync();
        await db.CurrentAccounts.Where(a => a.Id == _accountId).ExecuteDeleteAsync();
        await db.Counterparties.IgnoreQueryFilters().Where(c => c.Id == _cardId).ExecuteDeleteAsync();
    }

    /// <summary>One movement in a unit of work of its own, through the ledger's one writer — as a request posts it.</summary>
    private async Task PostAsync(
        SettlementUnit unit,
        CurrentAccountEntryType type,
        decimal amount,
        int day,
        LedgerDirection? direction = null
    )
    {
        await using var db = fixture.CreateContext(_owner);

        var entry = CurrentAccountEntry.Create(
            _accountId,
            unit,
            amount,
            type,
            new CurrentAccountEntryContext(October.AddDays(day - 1), ActorId: 1, ActorFullName: "Ayşe"),
            direction
        );

        await LedgerPosting.ApplyAsync(db, entry, CancellationToken.None);
        await db.SaveChangesAsync();
    }

    /// <summary>Every page of the ledger as the screen reads it, top to bottom.</summary>
    private async Task<List<CurrentAccountEntryDto>> ReadAsync(
        int pageSize,
        SettlementUnit? unit = null,
        DateTimeOffset? from = null,
        DateTimeOffset? to = null
    )
    {
        var rows = new List<CurrentAccountEntryDto>();
        var pageNumber = 0;
        bool more;

        do
        {
            await using var db = fixture.CreateContext(_owner);

            var page = await new GetCurrentAccountEntriesQueryHandler(
                db,
                _owner,
                new SaleInvoiceBadges(db, _owner)
            ).Handle(
                new GetCurrentAccountEntriesQuery
                {
                    CounterpartyId = _cardId,
                    Unit = unit,
                    From = from,
                    To = to,
                    PageNumber = ++pageNumber,
                    PageSize = pageSize,
                },
                CancellationToken.None
            );

            rows.AddRange(page.Value.Items);
            more = page.Value.HasNextPage;
        } while (more);

        return rows;
    }

    /// <summary>
    /// Where the account stood after each of its movements: all of them, oldest first by date and then by id,
    /// summed register by register.
    /// </summary>
    private async Task<Dictionary<int, decimal>> ExpectedAsync()
    {
        await using var db = fixture.CreateContext(_owner);

        var all = await db
            .CurrentAccountEntries.AsNoTracking()
            .Where(e => e.CurrentAccountId == _accountId)
            .OrderBy(e => e.OccurredAt)
            .ThenBy(e => e.Id)
            .ToListAsync();

        var running = new Dictionary<SettlementUnit, decimal>();
        var after = new Dictionary<int, decimal>();

        foreach (var entry in all)
        {
            running[entry.Unit] = running.GetValueOrDefault(entry.Unit) + entry.Amount;
            after[entry.Id] = running[entry.Unit];
        }

        return after;
    }

    private static void AssertBalances(Dictionary<int, decimal> expected, List<CurrentAccountEntryDto> rows) =>
        Assert.All(rows, row => Assert.Equal(expected[row.Id], row.BalanceAfter));

    /// <summary>
    /// Whatever the page size — the whole ledger at once, a page that ends between the two movements of one
    /// instant, one movement a page — each row carries the figure the whole account sums to at that row.
    /// </summary>
    [RequiresDockerFact]
    public async Task EveryPage_CarriesWhereTheAccountStoodAfterEachMovement()
    {
        var expected = await ExpectedAsync();

        foreach (var pageSize in new[] { 50, 3, 2, 1 })
        {
            var rows = await ReadAsync(pageSize);

            Assert.Equal(8, rows.Count);
            AssertBalances(expected, rows);

            // The newest row of each register is what the account holds now: 8.725,25 lira and 4,75 g of has.
            Assert.Equal(8_725.25m, rows.First(row => row.Unit == SettlementUnit.TRY).BalanceAfter);
            Assert.Equal(4.75m, rows.First(row => row.Unit == SettlementUnit.PureGoldGram).BalanceAfter);
        }
    }

    /// <summary>The entry dated in the past sits where its date puts it, and every line after it has it in.</summary>
    [RequiresDockerFact]
    public async Task AnEntryDatedInThePast_IsCountedWhereItIsRead()
    {
        var rows = await ReadAsync(pageSize: 3, SettlementUnit.TRY);

        // Newest first: the correction, the collection and the sale of the 8th, the collection of the 5th,
        // the late-typed sale of the 3rd, the first sale.
        Assert.Equal(
            [8_725.25m, 8_800.50m, 9_700.50m, 8_800.50m, 12_800.50m, 12_500.50m],
            rows.Select(row => row.BalanceAfter)
        );
    }

    [RequiresDockerFact]
    public async Task NarrowedToOneRegister_TheFiguresAreTheSame()
    {
        var expected = await ExpectedAsync();

        var lira = await ReadAsync(pageSize: 2, SettlementUnit.TRY);
        var gold = await ReadAsync(pageSize: 1, SettlementUnit.PureGoldGram);

        Assert.Equal(6, lira.Count);
        Assert.Equal(2, gold.Count);
        AssertBalances(expected, lira);
        AssertBalances(expected, gold);
    }

    /// <summary>A balance is where the account stood, not where the shown period leaves it.</summary>
    [RequiresDockerFact]
    public async Task APeriod_NarrowsTheRows_AndNotTheBalanceBesideThem()
    {
        var expected = await ExpectedAsync();
        var third = new DateTimeOffset(2026, 10, 3, 0, 0, 0, TimeSpan.Zero);
        var eighth = new DateTimeOffset(2026, 10, 8, 0, 0, 0, TimeSpan.Zero);

        var rows = await ReadAsync(pageSize: 2, from: third, to: eighth);

        // The late-typed sale of the 3rd, the collection of the 5th, and the two of the 8th.
        Assert.Equal(4, rows.Count);
        AssertBalances(expected, rows);
    }

    /// <summary>
    /// Has comes off a fiş with its milligram, and the ledger keeps the centigram. The entry and the balance it
    /// moves have to round one figure the same way — which is what lets the column be counted back from the
    /// balance at all. Left to the column, the entry was stored as −0,13 while the balance took −0,125: the
    /// account read 4,63 over entries that sum to 4,62.
    /// </summary>
    [RequiresDockerFact]
    public async Task AnAmountFinerThanTheLedger_MovesTheBalanceByWhatTheEntryStores()
    {
        await PostAsync(SettlementUnit.PureGoldGram, CurrentAccountEntryType.Collection, 0.125m, day: 13);

        decimal held;
        List<decimal> amounts;

        await using (var db = fixture.CreateContext(_owner))
        {
            held = await db
                .CurrentAccountBalances.Where(b =>
                    b.CurrentAccountId == _accountId && b.Unit == SettlementUnit.PureGoldGram
                )
                .Select(b => b.Balance)
                .SingleAsync();
            amounts = await db
                .CurrentAccountEntries.Where(e =>
                    e.CurrentAccountId == _accountId && e.Unit == SettlementUnit.PureGoldGram
                )
                .OrderBy(e => e.Id)
                .Select(e => e.Amount)
                .ToListAsync();
        }

        Assert.Equal([7.25m, -2.5m, -0.13m], amounts);
        Assert.Equal(4.62m, held);

        // And the newest line of the register reads the balance the card shows.
        var rows = await ReadAsync(pageSize: 50, SettlementUnit.PureGoldGram);
        Assert.Equal(held, rows[0].BalanceAfter);
        AssertBalances(await ExpectedAsync(), rows);
    }
}
