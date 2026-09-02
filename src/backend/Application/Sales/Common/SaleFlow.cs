using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Sales.Common;

/// <summary>One kind of item line over a period, as SQL hands it over.</summary>
/// <param name="Kind">The line's valuable, or <c>null</c> for a barcoded product.</param>
internal sealed record ItemLineGroup(ValuableKind? Kind, int LineCount, decimal Amount, decimal PureGoldGrams);

/// <summary>One (instrument, account) group of tender lines over a period, as SQL hands it over.</summary>
internal sealed record TenderLineGroup(
    TenderKind Kind,
    int? BankAccountId,
    int LineCount,
    decimal Amount,
    decimal Charged,
    decimal Net,
    decimal PureGoldGrams
);

/// <summary>
/// Sorting a period's lines into money and goods, and folding each into what a screen reads.
/// </summary>
/// <remarks>
/// <para><b>Money and goods are separated before direction is, and that ordering is the fix.</b> The
/// two sides of a fiş are "what the drawer gave" and "what it took", and a purchase fills them the
/// other way round from a sale: on a day of one ring sold for ₺42.000 and one hurda bought for
/// ₺60.000, both sides came to ₺102.000 and the screen reported ₺102.000 of sales and ₺102.000 of
/// takings. Neither number existed. Split by substance first and the same day reads as ₺42.000 taken
/// against ₺60.000 paid, and 4,626 has sold against 9,990 bought — four figures a jeweler recognises.</para>
///
/// <para>Pure, and tested without a database, for the same reason <c>TenderBreakdown</c> beside it is:
/// this is arithmetic over rows SQL has already grouped, and arithmetic that decides what a shop
/// thinks it earned should be provable in milliseconds.</para>
/// </remarks>
internal static class SaleFlow
{
    /// <summary>What the drawer gave: money handed over, and the goods sold.</summary>
    public static (decimal MoneyPaid, GoodsSideDto Sold) SplitItems(IEnumerable<ItemLineGroup> groups)
    {
        var classified = groups.Select(g => (Goods: g.Kind.ItemToGoodsKind(), Line: g)).ToList();

        return (
            // Cash out of the drawer — what a hurda alımı pays with. Not a sale, not goods, and the
            // one line that made this whole screen unreadable when it was counted as both.
            MoneyPaid: classified.Where(c => c.Goods is null).Sum(c => c.Line.Amount),
            Sold: Fold(
                classified
                    .Where(c => c.Goods is { } kind)
                    .Select(c => (Kind: c.Goods!.Value, c.Line.LineCount, c.Line.Amount, c.Line.PureGoldGrams))
            )
        );
    }

    /// <summary>What the drawer took: money received by instrument, and the goods bought.</summary>
    /// <param name="bankNames">
    /// Names for the accounts the rails landed in. Only the money side has any, which is why it is
    /// asked for here rather than inside <see cref="Fold"/>.
    /// </param>
    public static (IReadOnlyList<TenderTotalDto> Received, GoodsSideDto Bought) SplitTenders(
        IEnumerable<TenderLineGroup> groups,
        IReadOnlyDictionary<int, string> bankNames
    )
    {
        var classified = groups.Select(g => (Goods: g.Kind.ToGoodsKind(), Line: g)).ToList();

        return (
            // Cash, card and havale. Folded by the shared breakdown so this screen and the drawer
            // list cannot disagree about what an instrument took or which account it landed in.
            Received: TenderBreakdown.Fold(
                classified
                    .Where(c => c.Goods is null)
                    .Select(c => new TenderBankRow(
                        c.Line.Kind,
                        c.Line.BankAccountId,
                        c.Line.LineCount,
                        c.Line.Amount,
                        c.Line.Charged,
                        c.Line.Net
                    )),
                bankNames
            ),
            Bought: Fold(
                classified
                    .Where(c => c.Goods is { } kind)
                    .Select(c => (Kind: c.Goods!.Value, c.Line.LineCount, c.Line.Amount, c.Line.PureGoldGrams))
            )
        );
    }

    /// <summary>Folds classified lines into one row per kind, biggest first, under its own totals.</summary>
    /// <remarks>
    /// <para><b>The side's totals are summed from the rows below them, never asked for separately.</b>
    /// Two aggregates over the same lines can be read a moment apart and disagree, and a breakdown
    /// that does not add up to the heading above it is worse than no breakdown — the same rule
    /// <c>TenderBreakdown</c> was written under.</para>
    ///
    /// <para>Ordered by money rather than by fine gold: silver carries none, so a gold-first ordering
    /// would bury a shop's silver counter under rows worth a tenth of it.</para>
    /// </remarks>
    private static GoodsSideDto Fold(
        IEnumerable<(GoodsKind Kind, int LineCount, decimal Amount, decimal PureGoldGrams)> lines
    )
    {
        List<GoodsRowDto> rows =
        [
            .. lines
                .GroupBy(l => l.Kind)
                .Select(g => new GoodsRowDto(
                    g.Key,
                    g.Sum(l => l.LineCount),
                    g.Sum(l => l.Amount),
                    g.Sum(l => l.PureGoldGrams)
                ))
                .OrderByDescending(r => r.Amount),
        ];

        return new GoodsSideDto(rows.Sum(r => r.Amount), rows.Sum(r => r.PureGoldGrams), rows);
    }
}
