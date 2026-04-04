namespace KuyumSmart.Domain.Products;

public static class ProductErrors
{
    public static readonly Error GetByIdNotFound = Error.NotFound("Product.GetById.NotFound", "Product not found.");

    public static Error NotFound(int id) =>
        Error.NotFound("Product.NotFound", "Product with ID {0} was not found.", id);

    public static Error CreateCodeAlreadyExists(string code) =>
        Error.Conflict("Product.Create.CodeAlreadyExists", "A product with code '{0}' already exists.", code);

    public static Error UpdateCodeAlreadyExists(string code) =>
        Error.Conflict("Product.Update.CodeAlreadyExists", "A product with code '{0}' already exists.", code);

    public static Error CreateCustomBarcodeAlreadyExists(string barcode) =>
        Error.Conflict(
            "Product.Create.CustomBarcodeAlreadyExists",
            "A product with barcode '{0}' already exists.",
            barcode
        );

    public static Error UpdateCustomBarcodeAlreadyExists(string barcode) =>
        Error.Conflict(
            "Product.Update.CustomBarcodeAlreadyExists",
            "A product with barcode '{0}' already exists.",
            barcode
        );

    public static readonly Error ScanProductNotFound = Error.NotFound(
        "Product.Scan.NotFound",
        "No product found for the scanned barcode."
    );

    public static readonly Error ScanRequiresAuthentication = Error.Unauthorized(
        "Product.Scan.RequiresAuthentication",
        "Authentication is required to scan custom barcodes."
    );

    public static readonly Error ScanRequiresTenantContext = Error.Forbidden(
        "Product.Scan.RequiresTenantContext",
        "SuperAdmin must impersonate a tenant before scanning custom barcodes."
    );

    public static readonly Error CategoryNotFound = Error.NotFound(
        "Product.Update.CategoryNotFound",
        "Category not found."
    );

    public static readonly Error CreateStoreNotFound = Error.NotFound(
        "Product.Create.StoreNotFound",
        "Store not found."
    );

    public static Error ImageNotFoundInRemaining(int imageId) =>
        Error.Validation(
            "Product.Update.ImageNotFound",
            "Image with ID {0} was not found in remaining images.",
            imageId
        );

    public static readonly Error InvalidImageOrderFormat = Error.Validation(
        "Product.Update.InvalidImageOrderFormat",
        "Invalid image order format. Format must be 'existing:X' or 'new:X'."
    );

    public static Error RestoreNotInTrash(int id) =>
        Error.Validation(
            "Product.Restore.NotInTrash",
            "Product with ID {0} is not in the trash and cannot be restored.",
            id
        );

    public static Error RestorePeriodExpired(int id) =>
        Error.Validation(
            "Product.Restore.PeriodExpired",
            "The restore period (30 days) for product with ID {0} has expired.",
            id
        );

    public static Error ImageDeletionPartialFailure(int failedCount, int totalCount) =>
        Error.Problem(
            "Product.Update.ImageDeletionPartialFailure",
            "Image deletion failed: {0} of {1} image(s) could not be deleted. Operation cancelled.",
            failedCount,
            totalCount
        );

    public static Error MarkAsSoldNotActive(int id) =>
        Error.Validation(
            "Product.MarkAsSold.NotActive",
            "Product with ID {0} must be in Active state to be marked as sold.",
            id
        );

    public static Error MarkAsAvailableNotSold(int id) =>
        Error.Validation(
            "Product.MarkAsAvailable.NotSold",
            "Product with ID {0} must be in Sold state to be marked as available.",
            id
        );

    public static Error BulkPermanentDeleteNotAllInTrash(IEnumerable<int> missingIds) =>
        Error.Validation(
            "Product.BulkPermanentDelete.NotAllInTrash",
            "The following product IDs are not in the trash: {0}.",
            string.Join(", ", missingIds)
        );

    public static readonly Error EmptyTrashRequiresTenantSelection = Error.Validation(
        "Product.EmptyTrash.RequiresTenantSelection",
        "SuperAdmin must select a tenant before emptying trash."
    );
}
