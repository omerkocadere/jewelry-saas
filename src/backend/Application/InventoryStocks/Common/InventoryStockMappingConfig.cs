using KuyumSmart.Domain.InventoryStocks;

namespace KuyumSmart.Application.InventoryStocks.Common;

public class InventoryStockMappingConfig : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
        config
            .NewConfig<InventoryStockProductSnapshot, InventoryProductDto>()
            .Map(dest => dest.Id, src => src.ProductId);
    }
}
