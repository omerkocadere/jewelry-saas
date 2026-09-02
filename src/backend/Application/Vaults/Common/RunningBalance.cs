namespace KuyumSmart.Application.Vaults.Common;

/// <summary>
/// What the drawer held after each movement on a page — the column that answers "neden 32.000 var".
/// </summary>
/// <remarks>
/// <para><b>Counted back from the drawer, never replayed forward.</b> <c>VaultPosting</c> is the only
/// writer that moves a balance, so for one drawer and one valuable <c>VaultBalance.Quantity</c>
/// <i>is</i> the sum of every movement rather than a cached approximation of it. A forward replay
/// would agree whenever nothing is wrong and produce a plausible different number when something is —
/// and the screen would be showing the replay.</para>
///
/// <para><b>"Newer" is absolute, over the whole ledger.</b> Not the page, and not the filter. That is
/// what keeps the column exact on page nine and under a date range alike: the rows a March filter
/// hides still moved the drawer, and a running total that skipped April would describe a drawer that
/// never existed.</para>
///
/// <para><b>Nothing rounds.</b> Quantities are <c>(18,2)</c> on both tables and decimal subtraction is
/// exact. The module's three-decimal <c>Round</c> is for computed <i>fine-metal</i> grams; a jeweler
/// checking this column against the till by hand is counting kuruş.</para>
///
/// <para>Pure and tested without a database, for the same reason <c>SaleFlow</c> and
/// <c>TenderBreakdown</c> are: this is the arithmetic a shop will trust its cash count to.</para>
/// </remarks>
internal static class RunningBalance
{
    /// <summary>Walks a newest-first page down from what the drawer holds now.</summary>
    /// <param name="signedQuantities">
    /// One page, newest first — the order the list is read in, and the order the caller sorted by.
    /// Signed as stored: positive means the drawer held more afterwards.
    /// </param>
    /// <param name="currentQuantity">What the drawer holds of this valuable at this moment.</param>
    /// <param name="quantityNewerThanPage">
    /// Signed quantity of every movement strictly newer than the page's first row, over the
    /// <b>whole</b> ledger — not the page, and not the filter. Zero on the first page of an unfiltered
    /// list.
    /// </param>
    /// <returns>One balance per row, in the same order. Empty for an empty page.</returns>
    public static IReadOnlyList<decimal> Of(
        IReadOnlyList<decimal> signedQuantities,
        decimal currentQuantity,
        decimal quantityNewerThanPage
    )
    {
        var balances = new decimal[signedQuantities.Count];

        // Where the page starts: everything newer has already happened to the drawer, so unwinding it
        // gives what the drawer stood at immediately after the page's own first row.
        var running = currentQuantity - quantityNewerThanPage;

        for (var i = 0; i < signedQuantities.Count; i++)
        {
            balances[i] = running;
            running -= signedQuantities[i];
        }

        return balances;
    }
}
