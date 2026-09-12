using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.Common;

/// <summary>Metal that has left one drawer and not yet been accepted into the next.</summary>
/// <remarks>
/// <para><b>What counts as in transit is one rule, so it is written once.</b> A pending transfer's
/// contents sit in neither drawer's balances and are still the shop's — a transfer is an envelope
/// somebody is carrying across the shop, not a sale. Two screens ask this question: the physical stock
/// list and the cost-position report. They had a copy each, and the day <see cref="VaultTransferStatus.Pending"/>
/// gains a sibling — an "in review" leg, a partial acceptance — the two would start reporting different
/// totals for the same gold with nothing to catch it.</para>
///
/// <para>Attributed to the <b>source</b> drawer: both where it left from, and the only end a store
/// filter or a seller's assignment can place it at.</para>
/// </remarks>
internal static class InTransitTransfers
{
    /// <param name="sourceVaults">
    /// Narrows to transfers leaving these drawers. <c>null</c> asks across every drawer — what the cost
    /// position wants, since cost belongs to the shop rather than to a counter.
    /// </param>
    public static async Task<List<InTransitRow>> ReadAsync(
        IApplicationDbContext context,
        IQueryable<int>? sourceVaults,
        CancellationToken cancellationToken
    )
    {
        var rows = await context
            .VaultTransfers.AsNoTracking()
            .Where(t => t.Status == VaultTransferStatus.Pending)
            .WhereIf(sourceVaults is not null, t => sourceVaults!.Contains(t.SourceVaultId))
            .SelectMany(t => t.Items)
            .GroupBy(i => new
            {
                i.Kind,
                i.Currency,
                i.Purity,
                i.GoldCoinId,
            })
            .Select(g => new
            {
                g.Key.Kind,
                g.Key.Currency,
                g.Key.Purity,
                g.Key.GoldCoinId,
                Quantity = g.Sum(i => i.Quantity),
            })
            .ToListAsync(cancellationToken);

        return
        [
            .. rows.Select(r => new InTransitRow(
                ValuableRef.From(r.Kind, r.Currency, r.Purity, r.GoldCoinId),
                r.Quantity
            )),
        ];
    }
}

/// <summary>How much of one valuable is between drawers.</summary>
internal readonly record struct InTransitRow(ValuableRef Asset, decimal Quantity);
