namespace KuyumSmart.Domain.InventoryStocks;

public static class InventoryStockErrors
{
    public static Error NotFound(int id) =>
        Error.NotFound("InventoryStock.Get.NotFound", "Inventory scan session with ID {0} was not found.", id);

    public static Error ScanNotFound(int id) =>
        Error.NotFound("InventoryStock.Scan.NotFound", "Inventory scan session with ID {0} was not found.", id);

    public static readonly Error ScanNotOpen = Error.Conflict(
        "InventoryStock.Scan.NotOpen",
        "The inventory scan session is not open."
    );

    public static readonly Error ProductCodeNotFound = Error.NotFound(
        "InventoryStock.Scan.ProductCodeNotFound",
        "No product with that code was found in this store."
    );

    public static readonly Error NotAQrScan = Error.Problem(
        "InventoryStock.Scan.NotAQrScan",
        "This operation is only valid for QR-code inventory scan sessions."
    );

    public static readonly Error CannotFinalizeNotOwnerOrAdmin = Error.Forbidden(
        "InventoryStock.Scan.CannotFinalizeNotOwnerOrAdmin",
        "Only the session owner or a tenant administrator can finalize this scan."
    );

    public static readonly Error CannotCancelNotOwnerOrAdmin = Error.Forbidden(
        "InventoryStock.Scan.CannotCancelNotOwnerOrAdmin",
        "Only the session owner or a tenant administrator can cancel this scan."
    );

    public static readonly Error StartStoreNotFound = Error.NotFound(
        "InventoryStock.Start.StoreNotFound",
        "Store not found."
    );

    /// <summary>A stock officer tried to open a count in a store other than their own.</summary>
    public static readonly Error StartStoreForbidden = Error.Forbidden(
        "InventoryStock.Start.StoreForbidden",
        "You can only start a count in your own store."
    );

    public static readonly Error StartCategoryNotFound = Error.NotFound(
        "InventoryStock.Start.CategoryNotFound",
        "Category not found."
    );

    public static readonly Error StoreHasActiveQrScan = Error.Conflict(
        "InventoryStock.Scan.StoreHasActiveQrScan",
        "This store already has an open QR scan session. Close or cancel it before starting a new one."
    );

    public static readonly Error NotAParticipant = Error.Forbidden(
        "InventoryStock.Scan.NotAParticipant",
        "You are not a participant of this scan session. Join the session before scanning."
    );
}
