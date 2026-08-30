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
/// <para><b>Three figures per instrument, and the gaps between them are the point.</b> <c>Amount</c>
/// settles the fişler — the goods price the customer agreed to. <c>Charged</c> is what the terminals
/// were given, which is what the bank's POS statement will say. <c>Net</c> is what the bank actually
/// deposited. A customer-borne card separates the first two and a store-borne one separates the last
/// two, which is why a day needs all three stored and why no two of them imply the third.</para>
///
/// <para><b>What a store-borne fee cost the shop is <c>Amount − Net</c></b>, and no column carries it
/// separately. A customer-borne card leaves those two equal, so the subtraction names the shop's own
/// cost by itself — per instrument, per account, and rolled up for the period as
/// <c>CommissionBorne</c>, folded from the same rows the screen draws rather than counted a second
/// way. The bearer never has to survive the grouping.</para>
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
            })
            .ToListAsync(cancellationToken);

        var bankNames = await context.BankAccountNamesAsync(
            byTenderAndBank.Select(r => r.BankAccountId),
            cancellationToken
        );

        var tenderTotals = TenderBreakdown.Fold(
            byTenderAndBank.Select(r => new TenderBankRow(
                r.TenderKind,
                r.BankAccountId,
                r.LineCount,
                r.Amount,
                r.Charged,
                r.Net
            )),
            bankNames
        );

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
                // Folded from the very rows the screen is about to draw, so the headline and the
                // breakdown under it cannot disagree and send the reader hunting a missing lira. A
                // customer-borne card leaves Amount and Net equal, so this subtraction picks out the
                // store-borne lines on its own — the bearer never has to survive the grouping.
                tenderTotals.Sum(t => t.Amount - t.Net),
                tenderTotals
            )
        );
    }
}
