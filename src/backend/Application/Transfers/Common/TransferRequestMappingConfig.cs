using KuyumSmart.Domain.Transfers;

namespace KuyumSmart.Application.Transfers.Common;

public sealed class TransferRequestMappingConfig : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
        // SourceStoreName, TargetStoreName and ReviewedByUserId resolve by Mapster flattening convention.
        // ItemsCount, TotalGrossWeight and RequestedByUserId need explicit mapping.
        // Items.Count must be explicit: Mapster's flattening doesn't translate collection .Count
        // to a correlated COUNT(*) subquery in ProjectTo — it returns 0 when the collection isn't loaded.
        config
            .NewConfig<TransferRequest, TransferRequestSummaryDto>()
            .Map(dest => dest.ItemsCount, src => src.Items.Count)
            // Like ItemsCount, this must be explicit so Mapster projects it to a correlated SUM
            // subquery. Sums the snapshotted weight on the items themselves (no product join), so the
            // total stays correct even if a product was later edited or deleted.
            .Map(dest => dest.TotalGrossWeight, src => src.Items.Sum(i => i.GrossWeight ?? 0m))
            // Only the ID. The requester and reviewer names used to be concatenated here off the
            // CreatedByUser / ReviewedByUser navigations, which carry the soft-delete query filter —
            // so the moment either account was deleted the column went blank. GetTransferRequestsQuery
            // now resolves both names after paging, against a Users query that lifts that filter.
            // Losing the two JOINs from this projection is a free win on a paginated list.
            .Map(dest => dest.RequestedByUserId, src => src.CreatedBy);
    }
}
