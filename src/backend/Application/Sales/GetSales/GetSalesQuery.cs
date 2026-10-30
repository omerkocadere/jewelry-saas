using KuyumSmart.Application.Confidentiality;
using KuyumSmart.Application.Counterparties.Common;
using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Application.Sales.Invoicing.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Sales;

namespace KuyumSmart.Application.Sales.GetSales;

/// <summary>The fiş list, newest first.</summary>
/// <remarks>
/// Not cacheable: a seller refreshes this while working, and a fiş completed thirty seconds ago that
/// is not on it reads as a sale that did not save.
/// </remarks>
public sealed record GetSalesQuery
    : QueryParamsBase,
        IQuery<PaginatedList<SaleDocumentListItemDto>>,
        ITenantScoped,
        ISaleFilter
{
    /// <summary>
    /// Left null every drawer the caller can reach is included. Nullable because minimal-API binding
    /// makes a non-nullable value type on an <c>[AsParameters]</c> record required.
    /// </summary>
    public int? VaultId { get; init; }

    public int? CounterpartyId { get; init; }

    public SaleDocumentStatus? Status { get; init; }

    /// <inheritdoc cref="ISaleFilter.From" />
    public DateOnly? From { get; init; }

    /// <inheritdoc cref="ISaleFilter.To" />
    public DateOnly? To { get; init; }

    // SearchTerm comes from QueryParamsBase and satisfies ISaleFilter as it stands.
}

internal sealed class GetSalesQueryHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    SaleInvoiceBadges invoiceBadges
) : IQueryHandler<GetSalesQuery, PaginatedList<SaleDocumentListItemDto>>
{
    public async Task<Result<PaginatedList<SaleDocumentListItemDto>>> Handle(
        GetSalesQuery request,
        CancellationToken cancellationToken
    )
    {
        // The tenant filter does not narrow to a drawer, so without this a seller sees every branch's
        // takings. Admins see the lot; everyone else sees the drawers they are assigned to.
        var reachable = context.Vaults.AsNoTracking().OfAnyKind().Accessible(currentUser).Select(v => v.Id);

        // What the tenant makes is the owner's business, and the rule is EarningsConfidentiality's — the same
        // one the fiş screen reads through, applied over the built row rather than written into the
        // projection. The two used to disagree: the profit column was gated here with a ternary while
        // the rate and its source were emitted unconditionally, so a seller's list published a figure
        // the fiş screen withholds. Enforced on the wire, never on the screen: hiding a column in a
        // template is an honest UI and the payload is one fetch away in any browser.
        var showsEarnings = currentUser.CanSeeEarnings;

        // Whose name a row may carry, and whose name the search may match. A fiş rung to a workshop —
        // a bar handed over against what it is owed — is still a row of the drawer it left, but a
        // seller is not handed the workshop's name with it: see CounterpartyAccess.
        var cards = context.Counterparties.VisibleTo(currentUser);

        var documents = context.SaleDocuments.AsNoTracking().ApplySaleFilters(request, reachable, cards);

        // Counted on the documents rather than on the projection: every row below carries correlated
        // reads — a customer, a drawer, its line counts, its profit rows — that a COUNT has no use for.
        var page = await documents
            .OrderByDescending(d => d.OccurredAt)
            .ThenByDescending(d => d.Id)
            .Select(d => new SaleDocumentListItemDto(
                d.Id,
                d.DocumentNo,
                d.Status,
                d.OccurredAt,
                d.CounterpartyId,
                cards.Where(c => c.Id == d.CounterpartyId).Select(c => c.FullName).FirstOrDefault(),
                context.Vaults.Where(v => v.Id == d.VaultId).Select(v => v.Name).FirstOrDefault() ?? string.Empty,
                d.Currency,
                d.ItemsTotal,
                d.TendersTotal,
                d.CurrentAccountAmount,
                d.PureGoldOut,
                d.PureGoldIn,
                d.SellerFullName,
                d.Items.Count + d.Tenders.Count,
                d.Kind,
                d.Profits.OrderBy(p => p.Unit).Select(p => new ProfitAmountDto(p.Unit, p.Amount)).ToList(),
                d.IsProfitUncomputed,
                d.PureGoldRate,
                d.PureGoldRateSource,
                null
            ))
            .PageByAsync(request, documents, cancellationToken);

        // Each row's invoice, read for the page rather than joined into it: whether a fiş can still be invoiced is a
        // rule over its lines, asked in code — the same rule the issue applies.
        var invoices = await invoiceBadges.ForSalesAsync([.. page.Items.Select(row => row.Id)], cancellationToken);

        return Result.Success(
            page.Map(row =>
                EarningsConfidentiality.Redact(row with { Invoice = invoices.GetValueOrDefault(row.Id) }, showsEarnings)
            )
        );
    }
}
