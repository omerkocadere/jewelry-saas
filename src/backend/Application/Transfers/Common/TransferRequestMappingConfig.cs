using KuyumSmart.Domain.Transfers;

namespace KuyumSmart.Application.Transfers.Common;

public sealed class TransferRequestMappingConfig : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
        // SourceStoreName and TargetStoreName resolve by Mapster flattening convention.
        // ItemsCount and user full-name concatenations need explicit mapping.
        // Items.Count must be explicit: Mapster's flattening doesn't translate collection .Count
        // to a correlated COUNT(*) subquery in ProjectTo — it returns 0 when the collection isn't loaded.
        config
            .NewConfig<TransferRequest, TransferRequestSummaryDto>()
            .Map(dest => dest.ItemsCount, src => src.Items.Count)
            // Like ItemsCount, this must be explicit so Mapster projects it to a correlated SUM
            // subquery. Sums the snapshotted weight on the items themselves (no product join), so the
            // total stays correct even if a product was later edited or deleted.
            .Map(dest => dest.TotalGrossWeight, src => src.Items.Sum(i => i.GrossWeight ?? 0m))
            .Map(
                dest => dest.RequestedByFullName,
                src => (src.CreatedByUser!.FirstName + " " + src.CreatedByUser.LastName).Trim()
            )
            .Map(
                dest => dest.ReviewedByFullName,
                src =>
                    src.ReviewedByUser != null
                        ? (src.ReviewedByUser.FirstName + " " + src.ReviewedByUser.LastName).Trim()
                        : null
            );
    }
}
