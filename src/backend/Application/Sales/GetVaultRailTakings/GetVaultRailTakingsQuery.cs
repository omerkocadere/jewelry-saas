using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Sales;

namespace KuyumSmart.Application.Sales.GetVaultRailTakings;

/// <summary>
/// Today's card and havale for every drawer the caller can reach, split by the account each landed in.
/// </summary>
/// <remarks>
/// <para><b>One question, one pass.</b> The drawer list draws every çekmece at once, and its rail
/// block used to own a resource per card: six drawers meant six summary requests, each running the
/// document aggregate, the tender aggregate and the bank-name lookup — eighteen round trips to paint
/// one screen. The question is <i>per</i> vault but it is a single question, so <c>VaultId</c> is in
/// the group key and the whole list is answered together.</para>
///
/// <para><b>Its own query rather than a shape of <c>GetSalesSummaryQuery</c>.</b> That one answers
/// "what did a drawer take over a period" and is read by a screen with one drawer on it. Giving
/// <c>SalesSummaryDto</c> a per-vault dimension would put a breakdown in front of that screen which it
/// has no use for, and make every caller decide which half it meant. What the two genuinely share —
/// the fold from grouped rows to per-instrument totals — is <see cref="TenderBreakdown"/>.</para>
///
/// <para><b>Rails only</b> — cash and metal are drawer <i>balances</i>, shown on the same card from the
/// vault itself, and a takings figure beside a balance for the same substance is two numbers answering
/// different questions under one heading.</para>
///
/// <para><b>The rails have a balance of their own now, and it is on another screen.</b> A card settles
/// into a bank account, which is a vault, so its money has a balance the way a çekmece's does — just
/// not on <i>this</i> card, which belongs to a drawer somebody stands at. What is at the bank is asked
/// on Varlıklarım and Banka Hesapları (<c>GetBankAccountBalancesQuery</c>); what came through this
/// drawer's terminal today is asked here.</para>
/// </remarks>
public sealed record GetVaultRailTakingsQuery : IQuery<IReadOnlyList<VaultRailTakingsDto>>, ITenantScoped;

internal sealed class GetVaultRailTakingsQueryHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    TimeProvider timeProvider
) : IQueryHandler<GetVaultRailTakingsQuery, IReadOnlyList<VaultRailTakingsDto>>
{
    /// <summary>
    /// Today's completed fişler across every drawer the caller can reach.
    /// </summary>
    /// <remarks>
    /// Completed only, on <c>GetSalesSummaryQuery</c>'s reasoning: these are takings, so a cancelled
    /// fiş is not netted off — a day showing both the sale and its reversal reads as twice the
    /// business that happened. No vault is named because the answer is per vault.
    /// </remarks>
    private sealed record TodaysRails(DateOnly? From, DateOnly? To) : ISaleFilter
    {
        public int? VaultId => null;
        public int? CounterpartyId => null;
        public SaleDocumentStatus? Status => SaleDocumentStatus.Completed;
        public string? SearchTerm => null;
    }

    public async Task<Result<IReadOnlyList<VaultRailTakingsDto>>> Handle(
        GetVaultRailTakingsQuery request,
        CancellationToken cancellationToken
    )
    {
        var today = timeProvider.GetUtcToday();
        var reachable = context.Vaults.AsNoTracking().OfAnyKind().Accessible(currentUser).Select(v => v.Id);
        var currency = await context.GetPreferredCurrencyAsync(currentUser, cancellationToken);

        // The same narrowing the summary applies to its money figures: a document keeps the currency
        // its prices were agreed in forever, and adding lira to dollar magnitudes yields a number in
        // no unit. There is no gram figure here to span the excluded ones.
        var documents = context
            .SaleDocuments.AsNoTracking()
            .ApplySaleFilters(new TodaysRails(today, today), reachable, context.Counterparties)
            .Where(d => d.Currency == currency);

        var grouped = await documents
            .SelectMany(d => d.Tenders.Select(t => new { d.VaultId, Tender = t }))
            .GroupBy(x => new
            {
                x.VaultId,
                x.Tender.TenderKind,
                x.Tender.SettlementVaultId,
            })
            .Select(g => new
            {
                g.Key.VaultId,
                g.Key.TenderKind,
                g.Key.SettlementVaultId,
                LineCount = g.Count(),
                Amount = g.Sum(x => x.Tender.LineAmount),
                Charged = g.Sum(x => x.Tender.ChargedAmount),
                // What the bank actually deposited. Short of Amount by exactly what the shop absorbed
                // on a store-borne card, which is the only place that cost is visible on a total.
                Net = g.Sum(x => x.Tender.NetAmount),
            })
            .ToListAsync(cancellationToken);

        // Which instruments are rails is decided here rather than in the WHERE clause, so the answer
        // comes from `SettlesAtABank` — the one definition of it — instead of a second list of
        // enum members in SQL that a new rail would have to be remembered into. The rows discarded are
        // one per (drawer, instrument, account) for a single day, which is nothing to fetch.
        var rails = grouped.Where(r => r.TenderKind.SettlesAtABank()).ToList();

        var bankNames = await context.VaultNamesAsync(rails.Select(r => r.SettlementVaultId), cancellationToken);

        var takings = rails
            .GroupBy(r => r.VaultId)
            .Select(g => new VaultRailTakingsDto(
                g.Key,
                currency,
                TenderBreakdown.Fold(
                    g.Select(r => new TenderBankRow(
                        r.TenderKind,
                        r.SettlementVaultId,
                        r.LineCount,
                        r.Amount,
                        r.Charged,
                        r.Net
                    )),
                    bankNames
                )
            ))
            .ToList();

        return Result.Success<IReadOnlyList<VaultRailTakingsDto>>(takings);
    }
}
