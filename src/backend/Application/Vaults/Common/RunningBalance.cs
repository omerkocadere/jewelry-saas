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
/// <para><b>One walk per valuable, down one mixed page.</b> A drawer's history is lira and grams and
/// pieces interleaved, and each of those has its own balance; the column used to be withheld from a
/// mixed list entirely, on the reasoning that ₺53.000 above 2,60 gr above ₺46.000 reads as a broken
/// series. But the rows are cards and every one of them names its own valuable, so the figure is
/// unambiguous where it sits — and withholding it meant the answer this screen exists to give was
/// missing from every visit that did not first pick a valuable, which was all of them.</para>
///
/// <para><b>"Newer" is absolute, over the whole ledger.</b> Not the page, and not the filter. That is
/// what keeps the column exact on page nine and under a date range alike: the rows a March filter
/// hides still moved the drawer, and a running total that skipped April would describe a drawer that
/// never existed.</para>
///
/// <para><b>One anchor serves every valuable, and that is not an approximation.</b> The page is a
/// contiguous slice of one global order, so between the page's own first row and a valuable's first
/// row on that page there is only page content — which by definition holds no newer row of that
/// valuable. The two anchors therefore select the same movements, and the caller needs one grouped
/// sum rather than one query per valuable.</para>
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
    /// <summary>One row of the page, as the walk needs it.</summary>
    /// <param name="Asset">Which valuable moved — the key both dictionaries are keyed by.</param>
    /// <param name="Quantity">Signed as stored: positive means the drawer held more afterwards.</param>
    public readonly record struct Row<TAsset>(TAsset Asset, decimal Quantity);

    /// <summary>Walks a newest-first page down from what the drawer holds now, valuable by valuable.</summary>
    /// <param name="rows">
    /// One page, newest first — the order the list is read in, and the order the caller sorted by.
    /// </param>
    /// <param name="heldNow">What the drawer holds of each valuable at this moment.</param>
    /// <param name="newerThanPage">
    /// Per valuable, the signed quantity of every movement strictly newer than the page's first row,
    /// over the <b>whole</b> ledger — not the page, and not the filter. Empty on the first page of an
    /// unfiltered list, where nothing is newer than the top row.
    /// </param>
    /// <returns>
    /// One balance per row, in the same order. <c>null</c> where the drawer has no balance row for
    /// that valuable at all: there is nothing to count back from, and zero would be an assertion the
    /// data does not support.
    /// </returns>
    public static IReadOnlyList<decimal?> Of<TAsset>(
        IReadOnlyList<Row<TAsset>> rows,
        IReadOnlyDictionary<TAsset, decimal> heldNow,
        IReadOnlyDictionary<TAsset, decimal> newerThanPage
    )
        where TAsset : notnull
    {
        var balances = new decimal?[rows.Count];

        // Where each valuable's walk starts: everything newer has already happened to the drawer, so
        // unwinding it gives what the drawer stood at immediately after that valuable's own first row
        // on this page.
        var running = new Dictionary<TAsset, decimal>();

        for (var i = 0; i < rows.Count; i++)
        {
            var (asset, quantity) = rows[i];

            if (!heldNow.TryGetValue(asset, out var held))
                continue;

            if (!running.TryGetValue(asset, out var balance))
            {
                newerThanPage.TryGetValue(asset, out var newer);
                balance = held - newer;
            }

            balances[i] = balance;
            running[asset] = balance - quantity;
        }

        return balances;
    }
}
