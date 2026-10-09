using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.CurrentAccounts;

/// <summary>
/// The balance an account stood at right after each movement of a page of its ledger — the "Bakiye"
/// column a ledger sheet carries beside the amount.
/// </summary>
/// <remarks>
/// A page is a slice of a long history, so the figure cannot be summed from the page: it is the sum of
/// <i>everything</i> up to that movement. The caller reads that sum once per unit, for the newest movement
/// of the page, and the rest follow by subtraction — each older movement's balance is the one after it
/// minus the movement that came after. One query per unit instead of one per row, and the column still
/// closes: <c>balance after − amount = balance before</c>, which is the line a reader checks by hand.
/// </remarks>
public static class RunningBalances
{
    /// <param name="newestFirst">The page's movements, newest first, in the order the ledger is read.</param>
    /// <param name="balanceAfterNewest">
    /// Per unit, the balance right after that unit's newest movement on the page — summed over the whole
    /// account, not the page. A unit with no movement on the page has no entry and needs none.
    /// </param>
    /// <returns>One balance per movement, in the same order. Each unit is its own register: a gram
    /// movement never moves a lira balance.</returns>
    public static IReadOnlyList<decimal> After(
        IReadOnlyList<(SettlementUnit Unit, decimal Amount)> newestFirst,
        IReadOnlyDictionary<SettlementUnit, decimal> balanceAfterNewest
    )
    {
        var running = new Dictionary<SettlementUnit, decimal>();
        var result = new decimal[newestFirst.Count];

        for (var i = 0; i < newestFirst.Count; i++)
        {
            var (unit, amount) = newestFirst[i];

            // The first movement of a unit seeds it from the account; every later one follows from the
            // movement just above it.
            var after = running.TryGetValue(unit, out var below)
                ? below
                : balanceAfterNewest[unit];

            result[i] = after;
            running[unit] = after - amount;
        }

        return result;
    }
}
