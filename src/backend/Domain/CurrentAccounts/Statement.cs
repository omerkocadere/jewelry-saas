using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.CurrentAccounts;

/// <summary>One row of an account statement, in the columns a Turkish ledger prints.</summary>
/// <param name="Debit">Borç — what this movement added to the customer's debt. Never negative.</param>
/// <param name="Credit">Alacak — what it took off. Never negative.</param>
/// <param name="RunningBalance">The balance after this movement, signed the way the ledger signs it.</param>
/// <remarks>
/// Exactly one of <paramref name="Debit"/> and <paramref name="Credit"/> is non-zero. The stored
/// amount is signed; a statement is not — a minus sign in a money column is how a customer stops
/// believing the paper.
/// </remarks>
public sealed record StatementLine(
    DateTimeOffset OccurredAt,
    CurrentAccountEntryType EntryType,
    string? Description,
    string ActorFullName,
    decimal Debit,
    decimal Credit,
    decimal RunningBalance
);

/// <summary>An account statement (cari ekstre) for one settlement unit over one period.</summary>
/// <param name="Unit">
/// A gram statement and a lira statement are two documents. Printing one under the other's heading
/// is the mistake this field exists to prevent.
/// </param>
/// <param name="OpeningBalance">Where the account stood before the first line — devir.</param>
public sealed record Statement(
    SettlementUnit Unit,
    decimal OpeningBalance,
    IReadOnlyList<StatementLine> Lines,
    decimal TotalDebit,
    decimal TotalCredit,
    decimal ClosingBalance
);

/// <summary>
/// The five fields a statement line is made of — everything <see cref="StatementBuilder.Build"/>
/// reads, and nothing else.
/// </summary>
/// <remarks>
/// Named so the caller can project straight to it in SQL. A statement over a five-year range on an
/// active account is thousands of rows, and materialising whole <see cref="CurrentAccountEntry"/>
/// entities to read five columns drags the source ids, the vault id and every audit stamp along with
/// them — for a page that prints none of it.
/// </remarks>
public sealed record StatementEntry(
    DateTimeOffset OccurredAt,
    CurrentAccountEntryType EntryType,
    string? Description,
    string ActorFullName,
    decimal Amount
)
{
    public static StatementEntry From(CurrentAccountEntry entry) =>
        new(entry.OccurredAt, entry.EntryType, entry.Description, entry.ActorFullName, entry.Amount);
}

/// <summary>
/// Turns a period's ledger entries into the statement a customer is handed when they ask "bende ne
/// kadar kaldı".
/// </summary>
/// <remarks>
/// The arithmetic has to close — <c>opening + Σborç − Σalacak = closing</c> — because that is the
/// line that lets the customer check the page by hand, which is what the page is for.
/// </remarks>
public static class StatementBuilder
{
    /// <param name="openingBalance">
    /// The sum of everything before the period. Computed by the caller in SQL: a customer of ten
    /// years has thousands of entries and none of them belong on this page.
    /// </param>
    /// <param name="entries">
    /// The period's entries, in any order. They are sorted here by when they happened — a running
    /// balance computed over the order the database felt like returning is a column of arbitrary
    /// numbers.
    /// </param>
    public static Statement Build(
        SettlementUnit unit,
        decimal openingBalance,
        IEnumerable<StatementEntry> entries
    )
    {
        var lines = new List<StatementLine>();
        var running = openingBalance;
        var totalDebit = 0m;
        var totalCredit = 0m;

        // OrderBy is stable, so entries sharing a timestamp — a sale and the collection written in the
        // same transaction — keep the order they were posted in. Reordering those would show the
        // customer a debt they never carried.
        foreach (var entry in entries.OrderBy(e => e.OccurredAt))
        {
            running += entry.Amount;

            var debit = entry.Amount > 0 ? entry.Amount : 0m;
            var credit = entry.Amount < 0 ? -entry.Amount : 0m;

            totalDebit += debit;
            totalCredit += credit;

            lines.Add(
                new StatementLine(
                    entry.OccurredAt,
                    entry.EntryType,
                    entry.Description,
                    entry.ActorFullName,
                    debit,
                    credit,
                    running
                )
            );
        }

        return new Statement(unit, openingBalance, lines, totalDebit, totalCredit, running);
    }
}
