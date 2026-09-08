using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Sales;

namespace KuyumSmart.Application.Sales.GetSales;

/// <summary>The fiş list, newest first.</summary>
/// <remarks>
/// Not cacheable: a seller refreshes this while working, and a fiş completed thirty seconds ago that
/// is not on it reads as a sale that did not save.
/// </remarks>
public sealed record GetSalesQuery : QueryParamsBase, IQuery<PaginatedList<SaleDocumentListItemDto>>, ITenantScoped, ISaleFilter
{
    /// <summary>
    /// Left null every drawer the caller can reach is included. Nullable because minimal-API binding
    /// makes a non-nullable value type on an <c>[AsParameters]</c> record required.
    /// </summary>
    public int? VaultId { get; init; }

    public int? CustomerId { get; init; }

    public SaleDocumentStatus? Status { get; init; }

    /// <inheritdoc cref="ISaleFilter.From" />
    public DateOnly? From { get; init; }

    /// <inheritdoc cref="ISaleFilter.To" />
    public DateOnly? To { get; init; }

    // SearchTerm comes from QueryParamsBase and satisfies ISaleFilter as it stands.
}

internal sealed class GetSalesQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IQueryHandler<GetSalesQuery, PaginatedList<SaleDocumentListItemDto>>
{
    public async Task<Result<PaginatedList<SaleDocumentListItemDto>>> Handle(
        GetSalesQuery request,
        CancellationToken cancellationToken
    )
    {
        // The tenant filter does not narrow to a drawer, so without this a seller sees every branch's
        // takings. Admins see the lot; everyone else sees the drawers they are assigned to.
        var reachable = context.Vaults.AsNoTracking().Accessible(currentUser).Select(v => v.Id);

        // Read once and captured into the projection, so the column is a constant `NULL` in the SQL
        // for a seller rather than a figure the API sends and the screen declines to draw.
        var showsProfit = currentUser.CanSeeEarnings;

        var page = await context
            .SaleDocuments.AsNoTracking()
            .ApplySaleFilters(request, reachable, context.Customers)
            .OrderByDescending(d => d.OccurredAt)
            .ThenByDescending(d => d.Id)
            .Select(d => new SaleDocumentListItemDto(
                d.Id,
                d.DocumentNo,
                d.Status,
                d.OccurredAt,
                d.CustomerId,
                context.Customers.Where(c => c.Id == d.CustomerId).Select(c => c.FullName).FirstOrDefault(),
                context.Vaults.Where(v => v.Id == d.VaultId).Select(v => v.Name).FirstOrDefault() ?? string.Empty,
                d.Currency,
                d.ItemsTotal,
                d.TendersTotal,
                d.CurrentAccountAmount,
                d.PureGoldOut,
                d.PureGoldIn,
                d.SellerFullName,
                d.Items.Count + d.Tenders.Count,
                showsProfit ? d.ItemProfitPureGold + d.TenderProfitPureGold : null,
                d.PureGoldRate,
                d.PureGoldRateSource
            ))
            .PageByAsync(request, cancellationToken);

        return Result.Success(page);
    }
}
