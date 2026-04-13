using KuyumSmart.Domain.Products;

namespace KuyumSmart.Domain.InventoryStocks;

public class InventoryStockDetail : BaseEntity<int>
{
    public int InventoryStockId { get; set; }
    public int ProductId { get; set; }

    // Navigation properties
    public virtual InventoryStock? InventoryStock { get; set; }
    public virtual Product? Product { get; set; }
}
