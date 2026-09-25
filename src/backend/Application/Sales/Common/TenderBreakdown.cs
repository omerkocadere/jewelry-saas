using KuyumSmart.Domain.Sales;

namespace KuyumSmart.Application.Sales.Common;

/// <summary>
/// One (instrument, account) group of tenders, as it comes back from SQL and before it is folded into
/// a per-instrument total.
/// </summary>
/// <remarks>
/// Grouped by both at once and folded in memory rather than aggregated twice: one pass is what makes
/// the split exact, because two aggregates over the same rows can be read a moment apart and disagree
/// — and a breakdown that does not sum to its own total is worse than no breakdown.
/// </remarks>
internal sealed record TenderBankRow(
    TenderKind TenderKind,
    int? SettlementVaultId,
    int LineCount,
    decimal Amount,
    decimal Charged,
    decimal Net
);

/// <summary>
/// Turning grouped tender rows into the shape the screens read.
/// </summary>
/// <remarks>
/// Shared by the period summary and the drawer list's rail block, which ask the same question over
/// different spans. Written once because the rules it encodes — which instruments carry an account
/// breakdown, what order the accounts come in, and that a nameless account is kept rather than hidden
/// — are rules about the answer, not about either caller.
/// </remarks>
internal static class TenderBreakdown
{
    /// <summary>Folds the groups back to one row per instrument, biggest first.</summary>
    /// <remarks>
    /// Ordered here rather than on each screen. "Which instrument carried the day" is the question
    /// both of them open with, and a fixed enum order makes the reader check every row to answer it —
    /// so both used to re-sort the list on arrival, in two places that were free to disagree about
    /// what "biggest" meant.
    /// </remarks>
    public static List<TenderTotalDto> Fold(
        IEnumerable<TenderBankRow> rows,
        IReadOnlyDictionary<int, string> bankNames
    ) =>
        [
            .. rows.GroupBy(r => r.TenderKind)
                .OrderByDescending(g => g.Sum(r => r.Amount))
                .Select(g => new TenderTotalDto(
                    g.Key,
                    g.Sum(r => r.LineCount),
                    g.Sum(r => r.Amount),
                    g.Sum(r => r.Charged),
                    g.Sum(r => r.Net),
                    // Only where the money lands at a bank. Cash would otherwise carry one nameless
                    // row repeating the total it already sits under.
                    g.Key.SettlesAtABank()
                        ?
                        [
                            .. g.OrderByDescending(r => r.Amount)
                                .Select(r => new TenderBankTotalDto(
                                    r.SettlementVaultId,
                                    r.SettlementVaultId is { } id ? bankNames.GetValueOrDefault(id) : null,
                                    r.LineCount,
                                    r.Amount,
                                    r.Charged,
                                    r.Net
                                )),
                        ]
                        : []
                )),
        ];
}
