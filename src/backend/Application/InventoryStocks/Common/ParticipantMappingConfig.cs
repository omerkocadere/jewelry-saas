using KuyumSmart.Domain.InventoryStocks;
using Mapster;

namespace KuyumSmart.Application.InventoryStocks.Common;

public sealed class ParticipantMappingConfig : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
        config
            .NewConfig<InventoryStockParticipant, ParticipantSummaryDto>()
            .Map(
                dest => dest.DisplayName,
                src =>
                    (src.User!.FirstName + " " + src.User.LastName).Trim() != ""
                        ? (src.User.FirstName + " " + src.User.LastName).Trim()
                        : src.User.UserName ?? src.User.Email ?? ""
            );
    }
}
