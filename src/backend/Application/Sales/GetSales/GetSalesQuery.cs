using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Sales;

namespace KuyumSmart.Application.Sales.GetSales;

/// <summary>The fiş list, newest first.</summary>
/// <remarks>
/// Not cacheable: a seller refreshes this while working, and a fiş completed thirty seconds ago that
/// is not on it reads as a sale that did not save.
/// </remarks>
public sealed record GetSalesQuery : QueryParamsBase, IQuery<PaginatedList<SaleDocumentListItemDto>>, ITenantScoped
{
    /// <summary>
    /// Left null every drawer the caller can reach is included. Nullable because minimal-API binding
    /// makes a non-nullable value type on an <c>[AsParameters]</c> record required.
    /// </summary>
    public int? VaultId { get; init; }

    public int? CustomerId { get; init; }

    public SaleDocumentKind? Kind { get; init; }

    public SaleDocumentStatus? Status { get; init; }

    public DateTimeOffset? From { get; init; }

    public DateTimeOffset? To { get; init; }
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
        var reachable = await context
            .Vaults.AsNoTracking()
            .Accessible(currentUser)
            .Select(v => v.Id)
            .ToListAsync(cancellationToken);

        var page = await context
            .SaleDocuments.AsNoTracking()
            .Where(d => reachable.Contains(d.VaultId))
            .WhereIf(request.VaultId, d => d.VaultId == request.VaultId!.Value)
            .WhereIf(request.CustomerId, d => d.CustomerId == request.CustomerId!.Value)
            .WhereIf(request.Kind, d => d.Kind == request.Kind!.Value)
            .WhereIf(request.Status, d => d.Status == request.Status!.Value)
            .WhereIf(request.From, d => d.OccurredAt >= request.From!.Value)
            // Exclusive upper bound over a full day: the client sends midnight, and a fiş at 14:00 on
            // the last day of the range belongs in it.
            .WhereIf(request.To, d => d.OccurredAt < request.To!.Value.AddDays(1))
            .OrderByDescending(d => d.OccurredAt)
            .ThenByDescending(d => d.Id)
            .Select(d => new SaleDocumentListItemDto(
                d.Id,
                d.DocumentNo,
                d.Kind,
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
                d.SellerFullName
            ))
            .PageByAsync(request);

        return Result.Success(page);
    }
}
