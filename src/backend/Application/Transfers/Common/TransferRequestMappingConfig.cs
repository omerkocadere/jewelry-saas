using KuyumSmart.Domain.Transfers;

namespace KuyumSmart.Application.Transfers.Common;

public sealed class TransferRequestMappingConfig : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
        // SourceStoreName, TargetStoreName, ItemsCount all resolve by Mapster flattening convention.
        // Only user full-name concatenations need explicit mapping.
        config
            .NewConfig<TransferRequest, TransferRequestSummaryDto>()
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
