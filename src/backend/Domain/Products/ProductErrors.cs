namespace KuyumSmart.Domain.Products;

public static class ProductErrors
{
    public static readonly Error GetByIdNotFound = Error.NotFound("Product.GetById.NotFound", "Product not found.");

    public static readonly Error GetByShortCodeNotFound = Error.NotFound(
        "Product.GetByShortCode.NotFound",
        "No product found for the specified short code."
    );

    public static readonly Error GetByShortCodeDemoNotFound = Error.NotFound(
        "Product.GetByShortCodeDemo.NotFound",
        "No product found for the specified short code."
    );

    public static readonly Error NotPublic = Error.Forbidden(
        "Product.GetByShortCode.NotPublic",
        "This product is not publicly accessible. Please contact the store owner."
    );

    /// <summary>
    /// Generic "not found" error for QR code access.
    /// Used for security purposes to prevent information disclosure.
    /// Detailed information is logged server-side.
    /// </summary>
    public static readonly Error QrCodeProductNotFound = Error.NotFound(
        "Product.GetByShortCode.QrCodeNotFound",
        "Product not found."
    );

    public static Error NotFound(int id) =>
        Error.NotFound("Product.NotFound", "Product with ID {0} was not found.", id);

    public static Error CreateCodeAlreadyExists(string code) =>
        Error.Conflict("Product.Create.CodeAlreadyExists", "A product with code '{0}' already exists.", code);

    public static Error UpdateCodeAlreadyExists(string code) =>
        Error.Conflict("Product.Update.CodeAlreadyExists", "A product with code '{0}' already exists.", code);

    public static readonly Error SuperAdminCannotCreateProduct = Error.Forbidden(
        "Product.Create.SuperAdminCannotCreate",
        "SuperAdmin cannot create products. Only store managers can add products for their own stores."
    );

    public static readonly Error SuperAdminCannotUpdateProduct = Error.Forbidden(
        "Product.Update.SuperAdminCannotUpdate",
        "SuperAdmin cannot update products. Only store managers can manage their own products."
    );

    public static readonly Error FixedCostRequired = Error.Validation(
        "Product.Pricing.FixedCostRequired",
        "Fixed cost is required when pricing mode is FixedCost."
    );

    public static readonly Error GramBasedFieldsRequired = Error.Validation(
        "Product.Pricing.GramBasedFieldsRequired",
        "Purity, gross weight, net weight, and workmanship are required when pricing mode is GramBased."
    );

    public static readonly Error CategoryNotFound = Error.NotFound(
        "Product.Update.CategoryNotFound",
        "Category not found."
    );

    public static readonly Error CreateCategoryNotFound = Error.NotFound(
        "Product.Create.CategoryNotFound",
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

    // Restore errors
    public static Error RestoreAlreadyPermanentlyDeleted(int id) =>
        Error.Validation(
            "Product.Restore.AlreadyPermanentlyDeleted",
            "Product with ID {0} has been permanently deleted and cannot be restored.",
            id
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

    // Permanent delete errors
    public static Error PermanentDeleteAlreadyDeleted(int id) =>
        Error.Validation(
            "Product.PermanentDelete.AlreadyDeleted",
            "Product with ID {0} has already been permanently deleted.",
            id
        );

    public static Error PermanentDeleteNotInTrash(int id) =>
        Error.Validation(
            "Product.PermanentDelete.NotInTrash",
            "Product with ID {0} is not in the trash and cannot be permanently deleted.",
            id
        );

    // Image deletion errors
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
}
