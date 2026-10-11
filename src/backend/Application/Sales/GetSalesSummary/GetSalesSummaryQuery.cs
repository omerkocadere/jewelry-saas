using KuyumSmart.Application.Confidentiality;
using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Sales;

namespace KuyumSmart.Application.Sales.GetSalesSummary;

/// <summary>
/// What crossed a counter over a period — money on one side, goods on the other.
/// </summary>
/// <remarks>
/// <para><b>Substance first, direction second.</b> A fiş has two sides, what the drawer gave and what
/// it took, and a purchase fills them the other way round from a sale. Reported as "satış" and
/// "tahsilat", a day of one ring sold for ₺42.000 and one hurda bought for ₺60.000 came back as
/// ₺102.000 against ₺102.000 — two totals each mixing lira with metal, neither of which happened. The
/// split now runs money/goods first and gives four figures instead: ₺42.000 taken, ₺60.000 paid, the
/// has of the ring sold and the has of the hurda bought. <c>SaleFlow</c> holds the rule and is tested
/// without a database.</para>
///
/// <para><b>Has is the valuation the profit was worked out from</b> — each line's stored
/// <c>FineValue</c>, per register (has altın on gold fişler, has gümüş on silver ones) — so the goods
/// panel and the earnings tiles beside it speak of one "has". A line nobody could value leaves its
/// group unknown rather than partly summed. <b>The endpoint is open to every tenant role, and a
/// product's has gives away its işçilik</b>, so the summary is built in full and handed to
/// <c>EarningsConfidentiality</c>, which takes every has off it for a reader who may not see earnings;
/// counts and money stay for everyone.</para>
///
/// <para><b>Three money figures per instrument, and the gaps between them are the point.</b>
/// <c>Amount</c> settles the fişler — the goods price the customer agreed to. <c>Charged</c> is what
/// the terminals were given, which is what the bank's POS statement will say. <c>Net</c> is what the
/// bank actually deposited. A customer-borne card separates the first two and a store-borne one
/// separates the last two, which is why a day needs all three stored and why no two of them imply the
/// third.</para>
///
/// <para><b>What a store-borne fee cost the shop is <c>Amount − Net</c></b>, and no column carries it
/// separately. A customer-borne card leaves those two equal, so the subtraction names the shop's own
/// cost by itself — per instrument, per account, and rolled up as <c>CommissionBorne</c>, folded from
/// the same rows the screen draws rather than counted a second way.</para>
///
/// <para><b>The split comes off the documents, and still should.</b> Card and transfer money does now
/// reach a <c>VaultMovement</c> — into the bank account it settles in, which is a vault like any other
/// — so this is no longer the only place those totals exist. It remains the right place for <i>this</i>
/// question: what came in today, per instrument, per fiş. A balance answers what is held, which is a
/// different question and a different screen. Off the documents is also why <c>SaleDocuments</c>
/// carries an index on <c>(VaultId, OccurredAt)</c>.</para>
///
/// <para>Selects through <see cref="ISaleFilter"/> like the list and the export, so the three cannot
/// disagree about which fişler a period holds — narrowed once, to the tenant's preferred currency,
/// because a sum across currencies is a number in no unit. <b>Every figure obeys that one narrowing,
/// has included</b>, so a row's two numbers are always counted over the same fişler;
/// <c>OtherCurrencyDocumentCount</c> is the honest remainder the screen shows instead.</para>
/// </remarks>
public sealed record GetSalesSummaryQuery : IQuery<SalesSummaryDto>, ITenantScoped, ISaleFilter
{
    public int? VaultId { get; init; }

    /// <summary>
    /// Narrows to one store's fişler — the dashboard's filter, wider than a drawer and narrower than the shop.
    /// </summary>
    /// <remarks>
    /// The summary's own, not <see cref="ISaleFilter"/>'s: the list and the export are asked about a drawer,
    /// never a store. It narrows what is reachable and widens nothing — a store the caller has no drawer in
    /// reads as empty.
    /// </remarks>
    public int? StoreId { get; init; }

    /// <inheritdoc cref="ISaleFilter.From" />
    /// <remarks>Falls back to today, as does <see cref="To"/> — a bare call answers for the day.</remarks>
    public DateOnly? From { get; init; }

    /// <inheritdoc cref="ISaleFilter.To" />
    /// <remarks><inheritdoc cref="From" path="/remarks" /></remarks>
    public DateOnly? To { get; init; }

    /// <summary>
    /// Completed only, so a cancelled fiş is not netted off — it is not counted at all. A period whose
    /// takings and reversals both show reads as twice the business that happened.
    /// </summary>
    SaleDocumentStatus? ISaleFilter.Status => SaleDocumentStatus.Completed;

    /// <summary>Never narrowed to one customer: the question is what the counter did, with anyone.</summary>
    int? ISaleFilter.CounterpartyId => null;

    /// <summary>A period is not looked up by name — the fiş list is where a document is found.</summary>
    string? ISaleFilter.SearchTerm => null;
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

        var reachable = context.Vaults.AsNoTracking().OfAnyKind().Accessible(currentUser).Select(v => v.Id);

        var currency = await context.GetPreferredCurrencyAsync(currentUser, cancellationToken);

        var documents = context
            .SaleDocuments.AsNoTracking()
            .ApplySaleFilters(filter, reachable, context.Counterparties)
            .WhereIf(request.StoreId, d => d.StoreId == request.StoreId!.Value);

        // One narrowing, applied to every line query below it. A document keeps the currency its
        // prices were agreed in forever, and adding lira and dollar magnitudes yields a number in no
        // unit — so the excluded documents are counted rather than vanished, and the screen says so.
        var counted = documents.Where(d => d.Currency == currency);

        // Sequential, never Task.WhenAll: IApplicationDbContext is scoped and not thread-safe, and
        // aggregates racing on one connection fail in ways that look like data problems.
        var documentCounts = await documents
            .GroupBy(_ => 1)
            .Select(g => new
            {
                DocumentCount = g.Count(d => d.Currency == currency),
                OtherCurrencyDocumentCount = g.Count(d => d.Currency != currency),
                OnAccount = g.Sum(d => d.Currency == currency ? d.CurrentAccountAmount : 0m),
            })
            .FirstOrDefaultAsync(cancellationToken);

        // Read from the lines rather than from the document's own ItemsTotal column: it is a fold of
        // exactly these lines, but folded before the money/goods split, so a document total cannot
        // tell the ₺60.000 handed over for a hurda apart from a ring sold for the same.
        //
        // Grouped on the line's own Kind, which is null for a barcoded product — a line is a product or
        // a valuable, never both, so the null arm is the product arm — and on the fiş's kind, which is
        // the register the line's has is in. Unvalued lines are counted rather than summed as nought:
        // one of them makes the whole group unknown.
        var itemGroups = await counted
            .SelectMany(
                d => d.Items,
                (d, i) =>
                    new
                    {
                        FisKind = d.Kind,
                        LineKind = i.Kind,
                        i.LineTotal,
                        i.FineValue,
                    }
            )
            .GroupBy(x => new { x.FisKind, x.LineKind })
            .Select(g => new
            {
                g.Key.FisKind,
                g.Key.LineKind,
                LineCount = g.Count(),
                Amount = g.Sum(x => x.LineTotal),
                Fine = g.Sum(x => x.FineValue),
                Unvalued = g.Count(x => x.FineValue == null),
            })
            .ToListAsync(cancellationToken);

        // Driven from the filtered documents rather than from the tenders table: the selective side is
        // the (VaultId, OccurredAt) index above, and a semi-join off the full tender table relegates
        // it to the inner side of the plan — a scan where a seek was the point of having that index.
        //
        // Grouped by account as well as by instrument and folded in memory rather than asked for
        // twice. One pass is what makes the split exact: two aggregates over the same rows could be
        // read a moment apart and disagree, and a breakdown that does not sum to its own total is
        // worse than no breakdown.
        //
        // Projected to anonymous types, not straight into the DTOs: EF cannot translate a GroupBy
        // whose Select calls a record constructor — it rewrites the aggregates as AsQueryable() calls
        // and gives up. The shapes are mapped after materialisation instead.
        var tenderGroups = await counted
            .SelectMany(
                d => d.Tenders,
                (d, t) =>
                    new
                    {
                        FisKind = d.Kind,
                        t.TenderKind,
                        t.SettlementVaultId,
                        t.LineAmount,
                        t.ChargedAmount,
                        t.NetAmount,
                        t.FineValue,
                    }
            )
            .GroupBy(x => new
            {
                x.TenderKind,
                x.SettlementVaultId,
                x.FisKind,
            })
            .Select(g => new
            {
                g.Key.TenderKind,
                g.Key.SettlementVaultId,
                g.Key.FisKind,
                LineCount = g.Count(),
                Amount = g.Sum(x => x.LineAmount),
                Charged = g.Sum(x => x.ChargedAmount),
                Net = g.Sum(x => x.NetAmount),
                Fine = g.Sum(x => x.FineValue),
                Unvalued = g.Count(x => x.FineValue == null),
            })
            .ToListAsync(cancellationToken);

        var bankNames = await context.VaultNamesAsync(tenderGroups.Select(r => r.SettlementVaultId), cancellationToken);

        // The one place a group's has is decided: known only when every line in it was valued. Who may
        // read it is not decided here — see the return.
        static decimal? FineOf(decimal? sum, int unvalued) => unvalued == 0 ? sum ?? 0m : null;

        var (paid, sold) = SaleFlow.SplitItems(
            itemGroups.Select(r => new ItemLineGroup(
                r.LineKind,
                r.FisKind.ToFineMetal(),
                r.LineCount,
                r.Amount,
                FineOf(r.Fine, r.Unvalued)
            ))
        );

        var (received, bought) = SaleFlow.SplitTenders(
            tenderGroups.Select(r => new TenderLineGroup(
                r.TenderKind,
                r.SettlementVaultId,
                r.FisKind.ToFineMetal(),
                r.LineCount,
                r.Amount,
                r.Charged,
                r.Net,
                FineOf(r.Fine, r.Unvalued)
            )),
            bankNames
        );

        // Built in full and then gated: a product's has is its işçilik plus its metal, this endpoint is
        // read at the counter, and what a seller may read is EarningsConfidentiality's to say.
        return Result.Success(
            EarningsConfidentiality.Redact(
                new SalesSummaryDto(
                    from,
                    to,
                    currency,
                    documentCounts?.DocumentCount ?? 0,
                    documentCounts?.OtherCurrencyDocumentCount ?? 0,
                    new MoneyFlowDto(received, paid, received.Amount - paid.Amount, documentCounts?.OnAccount ?? 0m),
                    new GoodsFlowDto(sold, bought, SaleFlow.Net(sold, bought))
                ),
                currentUser.CanSeeEarnings
            )
        );
    }
}
