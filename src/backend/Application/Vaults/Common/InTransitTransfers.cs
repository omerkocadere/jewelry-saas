using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.Common;

/// <summary>Metal that has left one drawer and not yet been accepted into the next.</summary>
/// <remarks>
/// <para><b>What counts as in transit is a rule of the transfer's, so it is named here</b> rather than
/// spelled inside the stock list that asks it. A pending transfer's contents sit in neither drawer's
/// balances and are still the tenant's — a transfer is an envelope somebody is carrying from one drawer
/// to the next, not a sale. The day <see cref="VaultTransferStatus.Pending"/> gains a sibling — an "in review" leg,
/// a partial acceptance — this is the one place that has to learn it.</para>
///
/// <para>Attributed to the <b>source</b> drawer: both where it left from, and the only end a store
/// filter or a seller's assignment can place it at.</para>
/// </remarks>
internal static class InTransitTransfers
{
    /// <param name="sourceVaults">The drawers the caller may read; transfers leaving any other are not its to see.</param>
    public static async Task<List<InTransitRow>> ReadAsync(
        IApplicationDbContext context,
        IQueryable<int> sourceVaults,
        CancellationToken cancellationToken
    )
    {
        var rows = await context
            .VaultTransfers.AsNoTracking()
            .Where(t => t.Status == VaultTransferStatus.Pending)
            .Where(t => sourceVaults.Contains(t.SourceVaultId))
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
