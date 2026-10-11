using KuyumSmart.Application.Common.UserNames;
using KuyumSmart.Application.Transfers.Common;
using KuyumSmart.Domain.Transfers;

namespace KuyumSmart.Application.Transfers.GetList;

public sealed record GetTransferRequestsQuery
    : QueryParamsBase,
        IQuery<PaginatedList<TransferRequestSummaryDto>>,
        ITenantScoped
{
    /// <summary>What the list may be sorted by — see <see cref="QueryParamsBase.SortableBy"/>.</summary>
    internal static readonly SortColumns Sorts = SortColumns.Of("created");

    public override SortColumns SortableBy(ICurrentUser caller) => Sorts;

    public TransferRequestStatus? Status { get; init; }
    public int? SourceStoreId { get; init; }
    public int? TargetStoreId { get; init; }
    public DateTimeOffset? CreatedAfter { get; init; }
    public DateTimeOffset? CreatedBefore { get; init; }

    // Multi-select filters — null or empty array means "no filter"
    public int[]? RequestedByUserIds { get; init; }
    public int[]? ReviewedByUserIds { get; init; }
}

internal sealed class GetTransferRequestsQueryHandler(IApplicationDbContext dbContext, ICurrentUser currentUser)
    : IQueryHandler<GetTransferRequestsQuery, PaginatedList<TransferRequestSummaryDto>>
{
    public async Task<Result<PaginatedList<TransferRequestSummaryDto>>> Handle(
        GetTransferRequestsQuery request,
        CancellationToken cancellationToken
    )
    {
        var query = dbContext.TransferRequests.AsQueryable();

        // StockOfficer can only see transfers involving their own store
        if (currentUser.IsStockOfficer)
        {
            var storeId = currentUser.StoreId!.Value;
            query = query.Where(x => x.SourceStoreId == storeId || x.TargetStoreId == storeId);
        }

        query = query
            .WhereIf(request.Status, x => x.Status == request.Status!.Value)
            .WhereIf(request.SourceStoreId, x => x.SourceStoreId == request.SourceStoreId!.Value)
            .WhereIf(request.TargetStoreId, x => x.TargetStoreId == request.TargetStoreId!.Value)
            .WhereIf(request.CreatedAfter, x => x.Created >= request.CreatedAfter!.Value)
            .WhereIf(request.CreatedBefore, x => x.Created <= request.CreatedBefore!.Value)
            .WhereIf(
                request.RequestedByUserIds is { Length: > 0 },
                x => request.RequestedByUserIds!.Contains((int)x.CreatedBy!)
            )
            .WhereIf(
                request.ReviewedByUserIds is { Length: > 0 },
                x => request.ReviewedByUserIds!.Contains(x.ReviewedByUserId!.Value)
            )
            .WhereIf(request.SearchTerm, x => x.Description != null && x.Description.Contains(request.SearchTerm!));

        var page = await query
            .OrderBy(request.OrderBy ?? "created desc", GetTransferRequestsQuery.Sorts)
            // Items.Count projects to a correlated COUNT(*) subquery, not a JOIN — no cartesian
            // explosion risk. AsSingleQuery suppresses EF Core's MultipleCollectionIncludeWarning
            // without adding the extra roundtrip that AsSplitQuery would introduce.
            .AsSingleQuery()
            .ProjectToPagedAsync<TransferRequestSummaryDto>(request, cancellationToken);

        // Names resolved after paging rather than joined in: the user rows carry the soft-delete
        // query filter, and lifting it inside this query would also lift it off TransferRequest,
        // which is itself soft-deletable — trading a blank name for leaked trashed transfers.
        var names = await dbContext.Users.ResolveAsync(
            page.Items.SelectMany(r => new[] { r.RequestedByUserId, r.ReviewedByUserId }),
            cancellationToken
        );

        return Result.Success(
            page.Map(r =>
                r with
                {
                    RequestedBy = names.Get(r.RequestedByUserId),
                    ReviewedBy = names.GetOrNull(r.ReviewedByUserId),
                }
            )
        );
    }
}
