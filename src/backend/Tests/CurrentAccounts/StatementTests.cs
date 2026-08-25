using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.CurrentAccounts;

/// <summary>
/// Pins the account statement (cari ekstre) — the document a customer is handed when they ask
/// "bende ne kadar kaldı".
/// </summary>
/// <remarks>
/// <para>An ekstre is read the way every Turkish ledger is read: an opening balance, then borç and
/// alacak columns, then a running balance down the right-hand side. Both columns hold positive
/// numbers — the ledger's signed amount is a storage detail, and printing a minus sign in a borç
/// column is how a customer stops believing the paper.</para>
///
/// <para>The arithmetic has to close: opening + Σborç − Σalacak = closing. That single line is what
/// makes the document checkable by hand, which is what it is for.</para>
/// </remarks>
public class StatementTests
{
    private const int AccountId = 42;
    private static readonly DateTimeOffset Noon = new(2026, 8, 22, 12, 0, 0, TimeSpan.Zero);

    private static CurrentAccountEntry Entry(CurrentAccountEntryType type, decimal amount, int hoursIn = 0) =>
        CurrentAccountEntry.Create(
            AccountId,
            SettlementUnit.TRY,
            amount,
            type,
            new CurrentAccountEntryContext(Noon.AddHours(hoursIn), ActorId: 1, ActorFullName: "Test Seller")
        );

    private static Statement Build(decimal opening, params CurrentAccountEntry[] entries) =>
        StatementBuilder.Build(SettlementUnit.TRY, opening, entries.Select(StatementEntry.From));

    [Fact]
    public void AnEmptyPeriod_StillCarriesTheOpeningBalanceThrough()
    {
        // A month with no movement is a legitimate statement, and the customer still owes what they owed.
        var statement = Build(15_000m);

        Assert.Empty(statement.Lines);
        Assert.Equal(15_000m, statement.ClosingBalance);
    }

    [Fact]
    public void TheRunningBalance_StartsFromTheOpeningBalance()
    {
        // Not from zero. A statement that ignores what came before is a different document.
        var statement = Build(15_000m, Entry(CurrentAccountEntryType.Sale, 5_000m));

        Assert.Equal(20_000m, Assert.Single(statement.Lines).RunningBalance);
    }

    [Fact]
    public void TheRunningBalance_MovesLineByLine()
    {
        var statement = Build(
            0m,
            Entry(CurrentAccountEntryType.Sale, 100_000m),
            Entry(CurrentAccountEntryType.Collection, 30_000m, hoursIn: 1),
            Entry(CurrentAccountEntryType.Sale, 5_000m, hoursIn: 2)
        );

        Assert.Equal([100_000m, 70_000m, 75_000m], statement.Lines.Select(l => l.RunningBalance));
    }

    [Fact]
    public void ASale_LandsInTheBorcColumn()
    {
        var line = Assert.Single(Build(0m, Entry(CurrentAccountEntryType.Sale, 5_000m)).Lines);

        Assert.Equal(5_000m, line.Debit);
        Assert.Equal(0m, line.Credit);
    }

    [Fact]
    public void ACollection_LandsInTheAlacakColumn_AsAPositiveNumber()
    {
        // Stored as −5,000; printed as 5,000 under alacak. A minus sign in a money column is how a
        // customer stops believing the paper.
        var line = Assert.Single(Build(0m, Entry(CurrentAccountEntryType.Collection, 5_000m)).Lines);

        Assert.Equal(5_000m, line.Credit);
        Assert.Equal(0m, line.Debit);
    }

    [Fact]
    public void EveryLine_FillsExactlyOneColumn()
    {
        var statement = Build(
            0m,
            Entry(CurrentAccountEntryType.Sale, 100_000m),
            Entry(CurrentAccountEntryType.Collection, 30_000m, hoursIn: 1),
            Entry(CurrentAccountEntryType.Purchase, 8_000m, hoursIn: 2),
            Entry(CurrentAccountEntryType.Payment, 2_000m, hoursIn: 3)
        );

        Assert.All(
            statement.Lines,
            line =>
            {
                Assert.True(line.Debit >= 0m && line.Credit >= 0m, "Neither column may print a negative.");
                Assert.True(line.Debit == 0m ^ line.Credit == 0m, "A movement is a borç or an alacak, never both.");
            }
        );
    }

    [Fact]
    public void TheStatementCloses()
    {
        // opening + Σborç − Σalacak = closing. The one line that makes the document checkable by hand.
        var statement = Build(
            15_000m,
            Entry(CurrentAccountEntryType.Sale, 100_000m),
            Entry(CurrentAccountEntryType.Collection, 30_000m, hoursIn: 1),
            Entry(CurrentAccountEntryType.Purchase, 8_000m, hoursIn: 2)
        );

        Assert.Equal(100_000m, statement.TotalDebit);
        Assert.Equal(38_000m, statement.TotalCredit);
        Assert.Equal(77_000m, statement.ClosingBalance);
        Assert.Equal(statement.OpeningBalance + statement.TotalDebit - statement.TotalCredit, statement.ClosingBalance);
    }

    [Fact]
    public void TheClosingBalance_MatchesTheLastRunningBalance()
    {
        // They are printed one under the other at the foot of the page.
        var statement = Build(
            15_000m,
            Entry(CurrentAccountEntryType.Sale, 100_000m),
            Entry(CurrentAccountEntryType.Collection, 30_000m, hoursIn: 1)
        );

        Assert.Equal(statement.Lines[^1].RunningBalance, statement.ClosingBalance);
    }

    [Fact]
    public void EntriesAreOrderedByWhenTheyHappened_NotByHowTheyArrived()
    {
        // The database returns rows in whatever order it likes unless told otherwise, and a running
        // balance computed over an unordered list is a column of arbitrary numbers.
        var statement = Build(
            0m,
            Entry(CurrentAccountEntryType.Sale, 5_000m, hoursIn: 2),
            Entry(CurrentAccountEntryType.Sale, 100_000m),
            Entry(CurrentAccountEntryType.Collection, 30_000m, hoursIn: 1)
        );

        Assert.Equal([100_000m, 70_000m, 75_000m], statement.Lines.Select(l => l.RunningBalance));
    }

    [Fact]
    public void EntriesAtTheSameInstant_KeepThePostingOrder()
    {
        // A sale and its collection are written in one transaction and share a timestamp. Reordering
        // them would show the customer a debt they never carried.
        var statement = Build(
            0m,
            Entry(CurrentAccountEntryType.Sale, 100_000m),
            Entry(CurrentAccountEntryType.Collection, 100_000m)
        );

        Assert.Equal([100_000m, 0m], statement.Lines.Select(l => l.RunningBalance));
    }

    [Fact]
    public void TheStatementRemembersItsUnit()
    {
        // A gram statement and a lira statement are two documents. Printing one under the other's
        // heading is the mistake this field exists to prevent.
        Assert.Equal(SettlementUnit.TRY, Build(0m).Unit);
    }
}
