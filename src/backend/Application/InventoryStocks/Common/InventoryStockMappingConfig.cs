using KuyumSmart.Domain.InventoryStocks;

namespace KuyumSmart.Application.InventoryStocks.Common;

public class InventoryStockMappingConfig : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
        config
            .NewConfig<InventoryStockParticipant, ParticipantSummaryDto>()
            .Map(
                dest => dest.DisplayName,
                src =>
                    (
                        (src.User!.FirstName + " " + src.User.LastName).Trim() != ""
                            ? (src.User.FirstName + " " + src.User.LastName).Trim()
                            : null
                    )
                    ?? src.User.UserName
                    ?? src.User.Email
                    ?? string.Empty
            );
    }
}
