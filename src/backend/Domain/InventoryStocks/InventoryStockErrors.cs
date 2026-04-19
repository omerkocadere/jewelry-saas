namespace KuyumSmart.Domain.InventoryStocks;

public static class InventoryStockErrors
{
    public static Error NotFound(int id) =>
        Error.NotFound("InventoryStock.Get.NotFound", "Inventory scan session with ID {0} was not found.", id);

    public static readonly Error InvalidProductType = Error.Validation(
        "InventoryStock.Products.InvalidType",
        "Invalid product type."
    );
}
