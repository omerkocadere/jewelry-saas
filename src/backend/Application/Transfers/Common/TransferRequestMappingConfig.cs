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
