using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Sales;

namespace KuyumSmart.Application.Sales.GetSalesSummary;

/// <summary>
/// What a drawer took in over a period, split by how it was paid.
/// </summary>
/// <remarks>
/// <para>The jeweler's own question: <i>"A numaralı deponun toplamında şu kadar nakit oluştu, şu
/// kadar banka havalesi oluşmuş."</i></para>
///
/// <para><b>Two figures per instrument, and the gap between them is the point.</b> <c>Amount</c>
/// settles the fişler and is what the shop received; <c>Charged</c> is what the terminals were given.
/// A day's card volume can only be tied out against the bank's statement against the second, and only
/// the first belongs in the takings — that a day has both is why <c>ChargedAmount</c> is stored.
/// (<c>Net</c> repeats <c>Amount</c> on everything written since the fiş began settling at the net,
/// and still differs on older store-borne cards.)</para>
///
/// <para><b>This is the only place card and transfer totals exist.</b> Neither reaches a
/// <c>VaultMovement</c> — the money is at the bank, not in the çekmece, and booking it as drawer cash
/// would inflate every morning count by exactly the card total. So the split comes off the documents,
/// which is why <c>SaleDocuments</c> carries an index on <c>(VaultId, OccurredAt)</c>.</para>
///
/// <para>Selects through <see cref="ISaleFilter"/> like the list and the export, so the three cannot
/// disagree about which fişler a day holds — with one deliberate narrowing: the <b>money</b> figures
/// sum only documents in the tenant's preferred currency, because a sum across currencies is a
/// number in no unit. Grams are one unit everywhere, so the gold position spans every document, and
/// <c>OtherCurrencyDocumentCount</c> is the honest remainder the screen shows instead of silently
/// thinning the day. The list still shows every document, each row in its own money.</para>
/// </remarks>
public sealed record GetSalesSummaryQuery : IQuery<SalesSummaryDto>, ITenantScoped, ISaleFilter
{
    public int? VaultId { get; init; }

    /// <inheritdoc cref="ISaleFilter.From" />
    /// <remarks>Falls back to today, as does <see cref="To"/> — a bare call answers for the day.</remarks>
    public DateOnly? From { get; init; }

    /// <inheritdoc cref="ISaleFilter.To" />
    /// <remarks><inheritdoc cref="From" path="/remarks" /></remarks>
    public DateOnly? To { get; init; }

    /// <summary>
    /// Takings, so a cancelled fiş is not netted off — it is not counted at all. A day whose takings
    /// and reversals both show reads as twice the business that happened.
    /// </summary>
    SaleDocumentStatus? ISaleFilter.Status => SaleDocumentStatus.Completed;

    /// <summary>Never narrowed to one customer: the question is what the drawer took, from anyone.</summary>
    int? ISaleFilter.CustomerId => null;
}

internal sealed class GetSalesSummaryQueryHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    TimeProvider timeProvider
) : IQueryHandler<GetSalesSummaryQuery, SalesSummaryDto>
{
    public async Task<Result<SalesSummaryDto>> Handle(GetSalesSummaryQuery request, CancellationToken cancellationToken)
    {
        var today = timeProvider.GetUtcToday();
        var from = request.From ?? today;
        var to = request.To ?? today;

        // Defaulted rather than left open: an omitted bound reads as "the day", and an unbounded
        // aggregate over every fiş the shop ever wrote is not what anyone asking meant.
        var filter = request with
        {
            From = from,
            To = to,
        };

        var reachable = context.Vaults.AsNoTracking().Accessible(currentUser).Select(v => v.Id);

        var currency = await context.GetPreferredCurrencyAsync(currentUser, cancellationToken);

        var documents = context.SaleDocuments.AsNoTracking().ApplySaleFilters(filter, reachable);

        // Money figures sum only documents in the preferred currency — a document keeps the currency
        // its prices were agreed in forever, and adding lira and dollar magnitudes yields a number in
        // no unit. Grams are one unit everywhere, so the gold position spans every document; the
        // excluded ones are counted rather than vanished, and the screen says so.
        var totals = await documents
            .GroupBy(_ => 1)
            .Select(g => new
            {
                DocumentCount = g.Count(d => d.Currency == currency),
                OtherCurrencyDocumentCount = g.Count(d => d.Currency != currency),
                ItemsTotal = g.Sum(d => d.Currency == currency ? d.ItemsTotal : 0m),
                TendersTotal = g.Sum(d => d.Currency == currency ? d.TendersTotal : 0m),
                CurrentAccountAmount = g.Sum(d => d.Currency == currency ? d.CurrentAccountAmount : 0m),
                PureGoldIn = g.Sum(d => d.PureGoldIn),
                PureGoldOut = g.Sum(d => d.PureGoldOut),
            })
            .FirstOrDefaultAsync(cancellationToken);

        // Driven from the filtered documents rather than from the tenders table: the selective side is
        // the (VaultId, OccurredAt) index above, and a semi-join off the full tender table relegates it
        // to the inner side of the plan — a scan where a seek was the point of having that index.
        //
        // Grouped by account as well as by instrument, and folded back to the instrument in memory
        // rather than asked for twice. One pass is what makes the split exact: two aggregates over the
        // same rows could be read a moment apart and disagree, and a breakdown that does not sum to
        // its own total is worse than no breakdown.
        //
        // Projected to an anonymous type, not straight into the DTO: EF cannot translate a GroupBy
        // whose Select calls a record constructor — it rewrites the aggregates as AsQueryable() calls
        // and gives up. The shape is mapped after materialisation instead.
        var byTenderAndBank = await documents
            .Where(d => d.Currency == currency)
            .SelectMany(d => d.Tenders)
            .GroupBy(t => new { t.TenderKind, t.BankAccountId })
            .Select(g => new
            {
                g.Key.TenderKind,
                g.Key.BankAccountId,
                LineCount = g.Count(),
                Amount = g.Sum(t => t.LineAmount),
                Charged = g.Sum(t => t.ChargedAmount),
                Net = g.Sum(t => t.NetAmount),
                // The fee the shop agreed to swallow. Not derivable from Amount and Net any more:
                // both arms of SettleCard now leave the line equal to the net, so the difference that
                // used to expose a store-borne fee is zero. Charged − Net is the bank's cut on every
                // card, and the bearer is the only thing that says whose money it was.
                CommissionBorne = g.Sum(t =>
                    t.CommissionBearer == Domain.Sales.CommissionBearer.Store ? t.ChargedAmount - t.NetAmount : 0m
                ),
            })
            .ToListAsync(cancellationToken);

        var bankNames = await BankAccountNamesAsync(byTenderAndBank.Select(r => r.BankAccountId), cancellationToken);

        var tenderTotals = byTenderAndBank
            .GroupBy(r => r.TenderKind)
            .OrderBy(g => g.Key)
            .Select(g => new TenderTotalDto(
                g.Key,
                g.Sum(r => r.LineCount),
                g.Sum(r => r.Amount),
                g.Sum(r => r.Charged),
                g.Sum(r => r.Net),
                // Only where the money lands at a bank. Cash would otherwise carry one nameless row
                // repeating the total it already sits under.
                g.Key.RequiresBankAccount()
                    ?
                    [
                        .. g.OrderByDescending(r => r.Amount)
                            .Select(r => new TenderBankTotalDto(
                                r.BankAccountId,
                                r.BankAccountId is { } id ? bankNames.GetValueOrDefault(id) : null,
                                r.LineCount,
                                r.Amount,
                                r.Charged,
                                r.Net
                            )),
                    ]
                    : []
            ))
            .ToList();

        return Result.Success(
            new SalesSummaryDto(
                from,
                to,
                currency,
                totals?.DocumentCount ?? 0,
                totals?.OtherCurrencyDocumentCount ?? 0,
                totals?.ItemsTotal ?? 0m,
                totals?.TendersTotal ?? 0m,
                totals?.CurrentAccountAmount ?? 0m,
                totals?.PureGoldIn ?? 0m,
                totals?.PureGoldOut ?? 0m,
                byTenderAndBank.Sum(r => r.CommissionBorne),
                tenderTotals
            )
        );
    }

    /// <summary>Names for the accounts the period's rails landed in, keyed by id.</summary>
    /// <remarks>
    /// A second round trip rather than a join, because the join would have to be an outer one: a card
    /// booked before the tender named its terminal has no account at all, and an inner join would drop
    /// exactly those rows — leaving a breakdown that quietly fails to add up to the total above it.
    /// </remarks>
    private async Task<Dictionary<int, string>> BankAccountNamesAsync(
        IEnumerable<int?> bankAccountIds,
        CancellationToken cancellationToken
    )
    {
        var ids = bankAccountIds.OfType<int>().Distinct().ToList();

        if (ids.Count == 0)
            return [];

        // WithDeleted, as on the fiş: an account closed since the money arrived must still name itself,
        // or a period that reconciled last week reads as landing nowhere today.
        return await context
            .BankAccounts.AsNoTracking()
            .WithDeleted()
            .Where(a => ids.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, a => a.Name, cancellationToken);
    }
}
