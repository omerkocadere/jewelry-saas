using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Sales.Common;

/// <summary>One kind of item line, on fişler of one register, over a period — as SQL hands it over.</summary>
/// <param name="Kind">The line's valuable, or <c>null</c> for a barcoded product.</param>
/// <param name="Metal">The has the lines' fişler count in; <c>null</c> on a fixed-cost fiş.</param>
/// <param name="Fine">
/// The lines' stored has, summed — or <c>null</c> when any of them has none. The caller decides that;
/// this record only carries the answer. Who may read it is decided after the fold, over the finished
/// summary.
/// </param>
internal sealed record ItemLineGroup(ValuableKind? Kind, FineMetal? Metal, int LineCount, decimal Amount, decimal? Fine);

/// <summary>One (instrument, account, register) group of tender lines over a period, as SQL hands it over.</summary>
/// <param name="Metal">The has the lines' fişler count in; <c>null</c> on a fixed-cost fiş.</param>
/// <param name="Fine">As on <see cref="ItemLineGroup"/>.</param>
internal sealed record TenderLineGroup(
    TenderKind Kind,
    int? SettlementVaultId,
    FineMetal? Metal,
    int LineCount,
    decimal Amount,
    decimal Charged,
    decimal Net,
    decimal? Fine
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
/// against ₺60.000 paid, and the has of the ring sold against the has of the hurda bought.</para>
///
/// <para><b>Goods are counted in the has their fiş valued them at</b> — the figure its profit is the
/// difference of — per register: has altın on gold fişler, has gümüş on silver ones, none on fixed-cost
/// ones. <b>All or nothing</b> per row: one line nobody could value makes its row, its side's total in
/// that register and the net in that register unknown, never a partial sum.</para>
///
/// <para>Pure, and tested without a database, for the same reason <c>TenderBreakdown</c> beside it is:
/// this is arithmetic over rows SQL has already grouped, and arithmetic that decides what a shop
/// thinks it holds should be provable in milliseconds.</para>
/// </remarks>
internal static class SaleFlow
{
    /// <summary>One goods line group, whichever side of the fiş it came from.</summary>
    private readonly record struct GoodsLine(GoodsKind Kind, FineMetal? Metal, int LineCount, decimal Amount, decimal? Fine);

    /// <summary>What the drawer gave: money handed over, and the goods sold.</summary>
    public static (MoneyPaidDto Paid, GoodsSideDto Sold) SplitItems(IEnumerable<ItemLineGroup> groups)
    {
        var classified = groups.Select(g => (Goods: g.Kind.ItemToGoodsKind(), Line: g)).ToList();

        // Cash out of the drawer — what a hurda alımı pays with. Not a sale, not goods, and the one
        // line that made this whole screen unreadable when it was counted as both. Money whatever
        // register its fiş counted in.
        var paid = classified.Where(c => c.Goods is null).ToList();

        return (
            Paid: new MoneyPaidDto(paid.Sum(c => c.Line.Amount), paid.Sum(c => c.Line.LineCount)),
            Sold: Fold(
                classified
                    .Where(c => c.Goods.HasValue)
                    .Select(c => new GoodsLine(
                        c.Goods!.Value,
                        c.Line.Metal,
                        c.Line.LineCount,
                        c.Line.Amount,
                        c.Line.Fine
                    ))
            )
        );
    }

    /// <summary>What the drawer took: money received by instrument, and the goods bought.</summary>
    /// <param name="bankNames">
    /// Names for the accounts the rails landed in. Only the money side has any, which is why it is
    /// asked for here rather than inside <see cref="Fold"/>.
    /// </param>
    public static (MoneyReceivedDto Received, GoodsSideDto Bought) SplitTenders(
        IEnumerable<TenderLineGroup> groups,
        IReadOnlyDictionary<int, string> bankNames
    )
    {
        var classified = groups.Select(g => (Goods: g.Kind.ToGoodsKind(), Line: g)).ToList();

        // Cash, card and havale. Merged back to one row per (instrument, account) first — the groups
        // arrive split by register too, and money is money whatever fiş it settled — then folded by
        // the shared breakdown, so this screen and the drawer list cannot disagree about what an
        // instrument took or which account it landed in.
        var received = TenderBreakdown.Fold(
            classified
                .Where(c => c.Goods is null)
                .GroupBy(c => (c.Line.Kind, c.Line.SettlementVaultId))
                .Select(g => new TenderBankRow(
                    g.Key.Kind,
                    g.Key.SettlementVaultId,
                    g.Sum(c => c.Line.LineCount),
                    g.Sum(c => c.Line.Amount),
                    g.Sum(c => c.Line.Charged),
                    g.Sum(c => c.Line.Net)
                )),
            bankNames
        );

        return (
            // Both totals summed from the very rows the screen draws, so a headline can never
            // disagree with the breakdown beneath it. A customer-borne card leaves Amount and Net
            // equal, so the subtraction picks out the store-borne lines on its own — the bearer
            // never has to survive the grouping.
            Received: new MoneyReceivedDto(received.Sum(t => t.Amount), received.Sum(t => t.Amount - t.Net), received),
            Bought: Fold(
                classified
                    .Where(c => c.Goods.HasValue)
                    .Select(c => new GoodsLine(
                        c.Goods!.Value,
                        c.Line.Metal,
                        c.Line.LineCount,
                        c.Line.Amount,
                        c.Line.Fine
                    ))
            )
        );
    }

    /// <summary>
    /// <c>Bought − Sold</c> in has, per register either side moved in, gold first.
    /// </summary>
    /// <remarks>
    /// A register one side never touched counts as nothing crossed that way — a known nought, not an
    /// unknown — while a <c>null</c> on either side leaves the register's net unknown.
    /// </remarks>
    public static IReadOnlyList<FineTotalDto> Net(GoodsSideDto sold, GoodsSideDto bought) =>
        [
            .. sold
                .Fine.Select(f => f.Unit)
                .Union(bought.Fine.Select(f => f.Unit))
                .Order()
                .Select(unit => new FineTotalDto(unit, FineIn(bought, unit) - FineIn(sold, unit))),
        ];

    /// <summary>A side's has in one register: its entry, or a nought where it moved nothing.</summary>
    private static decimal? FineIn(GoodsSideDto side, SettlementUnit unit) =>
        side.Fine.FirstOrDefault(f => f.Unit == unit) is { } entry ? entry.Amount : 0m;

    /// <summary>Folds goods lines into one row per kind and register, biggest first, under its own totals.</summary>
    /// <remarks>
    /// <para><b>The side's totals are summed from the rows below them, never asked for separately.</b>
    /// Two aggregates over the same lines can be read a moment apart and disagree, and a breakdown
    /// that does not add up to the heading above it is worse than no breakdown — the same rule
    /// <c>TenderBreakdown</c> was written under.</para>
    ///
    /// <para>Ordered by money rather than by has: the rows are in two metals and none, and only the
    /// money is one unit across all of them.</para>
    /// </remarks>
    private static GoodsSideDto Fold(IEnumerable<GoodsLine> lines)
    {
        List<GoodsRowDto> rows =
        [
            .. lines
                .GroupBy(l => (l.Kind, l.Metal))
                .Select(g => new GoodsRowDto(
                    g.Key.Kind,
                    g.Key.Metal?.ToSettlementUnit(),
                    g.Sum(l => l.LineCount),
                    g.Sum(l => l.Amount),
                    g.Key.Metal is null ? null : SumOrNull(g.Select(l => l.Fine))
                ))
                .OrderByDescending(r => r.Amount),
        ];

        List<FineTotalDto> fine =
        [
            .. rows.Where(r => r.FineUnit is not null)
                .GroupBy(r => r.FineUnit!.Value)
                .OrderBy(g => g.Key)
                .Select(g => new FineTotalDto(g.Key, SumOrNull(g.Select(r => r.Fine)))),
        ];

        return new GoodsSideDto(rows.Sum(r => r.Amount), fine, rows);
    }

    /// <summary>The sum, or <c>null</c> as soon as any term is unknown.</summary>
    private static decimal? SumOrNull(IEnumerable<decimal?> values) =>
        values.Aggregate((decimal?)0m, (sum, value) => sum is null || value is null ? null : sum + value);
}
