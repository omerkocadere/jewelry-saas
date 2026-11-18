namespace KuyumSmart.Domain.Products;

public static class ProductErrors
{
    public static Error NotFound(int id) =>
        Error.NotFound("Product.Get.NotFound", "Product with ID {0} was not found.", id);

    public static Error CodeAlreadyExists(string code) =>
        Error.Conflict("Product.CodeAlreadyExists", "A product with code '{0}' already exists.", code);

    public static Error CustomBarcodeAlreadyExists(string barcode) =>
        Error.Conflict("Product.CustomBarcodeAlreadyExists", "A product with barcode '{0}' already exists.", barcode);

    /// <summary>
    /// The generated <c>{CategoryCode}{seq:D5}</c> does not fit <see cref="ProductCodeRules.MaxLength"/>.
    /// Reachable two ways, neither of them the user's doing: a category seeded with a code longer
    /// than three letters (the column allows ten), or a tenant+category that has passed 99 999
    /// products so the counter needs a sixth digit. Surfaced as an error rather than left to the
    /// column, which would throw SqlException 8152 from SaveChanges with the sequence already spent.
    /// </summary>
    public static Error GeneratedCodeTooLong(string code) =>
        Error.Conflict(
            "Product.GeneratedCode.TooLong",
            "The generated product code '{0}' is longer than the {1} characters a code may have.",
            code,
            ProductCodeRules.MaxLength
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

    /// <summary>
    /// Single 404 for the public image lookup, covering "short code doesn't decode",
    /// "no such product" and "product has no images". Kept deliberately undifferentiated so an
    /// anonymous caller can't tell a real short code with no photo from one that decodes to nothing.
    /// </summary>
    public static readonly Error ImageNotFound = Error.NotFound(
        "Product.Image.NotFound",
        "No image found for the given short code."
    );

    public static Error ImageSizeInvalid(string size) =>
        Error.Validation(
            "Product.Image.SizeInvalid",
            "'{0}' is not a valid image size. Use small, medium or large.",
            size
        );

    public static readonly Error CategoryNotFound = Error.NotFound(
        "Product.Update.CategoryNotFound",
        "Category not found."
    );

    public static readonly Error CreateStoreNotFound = Error.NotFound(
        "Product.Create.StoreNotFound",
        "Store not found."
    );

    public static readonly Error UpdateStoreNotFound = Error.NotFound(
        "Product.Update.StoreNotFound",
        "Store not found."
    );

    public static readonly Error BulkMoveStoreNotFound = Error.NotFound(
        "Product.BulkMove.StoreNotFound",
        "Store not found."
    );

    public static Error ShortCodeMissing(int id) =>
        Error.Problem("Product.Label.ShortCodeMissing", "Product with ID {0} does not have a short code assigned.", id);

    public static Error ImageNotFoundInRemaining(int imageId) =>
        Error.Validation(
            "Product.Update.ImageNotFound",
            "Image with ID {0} was not found in remaining images.",
            imageId
        );

    public static readonly Error MeasurementValueRequired = Error.Validation(
        "Product.MeasurementValue.Required",
        "Measurement value is required for this category."
    );

    public static Error MeasurementValueOutOfRange(decimal min, decimal max) =>
        Error.Validation(
            "Product.MeasurementValue.OutOfRange",
            "Measurement value must be between {0} and {1}.",
            min,
            max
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

    /// <summary>
    /// The images uploaded but their rows could not be written, so the product was rolled back.
    /// </summary>
    public static readonly Error ImagesNotStored = Error.Failure(
        "Product.Create.ImagesNotStored",
        "The product images could not be stored."
    );

    public static Error ImageDeletionPartialFailure(int failedCount, int totalCount) =>
        Error.Failure(
            "Product.Update.ImageDeletionPartialFailure",
            "Image deletion failed: {0} of {1} image(s) could not be deleted. Operation cancelled.",
            failedCount,
            totalCount
        );

    public static Error MarkAsAvailableNotSold(int id) =>
        Error.Validation(
            "Product.MarkAsAvailable.NotSold",
            "Product with ID {0} must be in Sold state to be marked as available.",
            id
        );

    /// <summary>
    /// The piece went out on a fiş, so the fiş is what hands it back.
    /// </summary>
    /// <remarks>
    /// <para><b>Conflict, not validation.</b> Nothing about the request is malformed — the piece is
    /// sold and the caller is looking at it. What is wrong is the door: reverting here would put the
    /// ring on the shelf while the document stayed completed, leaving the drawer holding money for
    /// stock the tenant is free to sell again. The same shape <c>SaleErrors.ProductNotSellable</c>
    /// uses at the other end of the same journey.</para>
    ///
    /// <para>The fiş number rides along because a refusal without a next step leaves the seller
    /// holding the piece with nothing to do — the lesson already written into
    /// <c>Sale.Product.NotSellable.Sold</c>, which points the other way down this same road.</para>
    ///
    /// <para><b>Coded <c>SaleCustody</c>, not <c>MarkAsAvailable</c>.</b> Two doors return it —
    /// "Müsait Yap" and the edit form's state dropdown — so naming one of them in the code would tell
    /// anyone reading a log or branching on it that the rule belongs to a screen. It belongs to the
    /// piece; the question and the refusal live in <c>ProductSaleLookup</c>.</para>
    /// </remarks>
    public static Error HeldBySaleDocument(string documentNo) =>
        Error.Conflict(
            "Product.SaleCustody.HeldBySaleDocument",
            "Product went out on sale document {0}; cancel that document to return it to stock.",
            documentNo
        );

    /// <summary>
    /// A sold piece's metal and pricing mode belong to the sale, so they may not be edited under it.
    /// </summary>
    /// <remarks>
    /// <para><b>Conflict, not validation.</b> Nothing is wrong with the card the seller typed — a
    /// gram-based gold ring is a perfectly good card. What is wrong is the piece: it is sold, and those
    /// two fields are the register and the existence of the has its sale sealed. The reasoning lives in
    /// <c>SoldPieceValuationLock</c>.</para>
    ///
    /// <para><b>Under <c>SaleCustody</c> with <see cref="HeldBySaleDocument"/>,</b> because it is the
    /// second of the same kind of refusal: the sale has custody of part of the card until the piece
    /// comes back, and a log reader branching on the feature gets both.</para>
    ///
    /// <para>No fiş number rides along, and none could: the rule holds for a piece sold loose at the
    /// product screen exactly as it does for one sold at the till. The next step is the same at both —
    /// put the piece back in stock — and it is named in the message.</para>
    /// </remarks>
    public static readonly Error SaleStateNotEditable = Error.Conflict(
        "Product.Form.SaleStateNotEditable",
        "A product's sale state is not edited from the product form. Sell it on a fiş; bring it back by cancelling the fiş or with Mark as Available."
    );

    public static readonly Error SealedValuationBasis = Error.Conflict(
        "Product.SaleCustody.SealedValuationBasis",
        "Product is sold; its metal type and pricing mode are sealed with the sale. Return it to stock before changing them."
    );

    /// <summary>
    /// A sold piece's store was changed on its card.
    /// </summary>
    /// <remarks>
    /// The piece left from one store, on that store's fiş and through that store's drawer. The sales
    /// reports read the store off that fiş; the inventory report's sales rate and the product screens
    /// read it live off the card, and moving the card would move the sale into another store's figures
    /// there, months after it happened.
    /// </remarks>
    public static readonly Error SealedStore = Error.Conflict(
        "Product.SaleCustody.SealedStore",
        "Product is sold; the store it was sold from is sealed with the sale. Return it to stock before moving it."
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

    public static Error BulkMoveProductsNotFound(IEnumerable<int> missingIds) =>
        Error.NotFound(
            "Product.BulkMove.MissingIds",
            "The following product IDs were not found or are in trash: {0}.",
            string.Join(", ", missingIds)
        );

    public static readonly Error EpcTenantIdOverflow = Error.Problem(
        "Product.Label.EpcTenantIdOverflow",
        "Tenant ID exceeds the EPC encoding limit of 99999. Contact support."
    );

    /// <summary>
    /// A piece that is not gram-based gold was sent with a drawer to be labelled out of.
    /// </summary>
    /// <remarks>
    /// A drawer's unbarcoded goods are gold by hallmark and by gram, so only a piece with a gold
    /// hallmark and a weight has anything to take out of them.
    /// </remarks>
    public static readonly Error UnbarcodedSourceNeedsGoldWeight = Error.Validation(
        "Product.UnbarcodedSource.NeedsGoldWeight",
        "Only a gram-based gold piece can be labelled out of a drawer's unbarcoded goods."
    );

    /// <summary>The drawer named stands in another store than the one the piece is going to.</summary>
    /// <remarks>
    /// A piece labelled in Avcılar out of a Kuyumcukent drawer would be goods moving between stores with
    /// no transfer behind them.
    /// </remarks>
    public static readonly Error UnbarcodedSourceInAnotherStore = Error.Validation(
        "Product.UnbarcodedSource.InAnotherStore",
        "The drawer is not a drawer of the store this piece is being added to."
    );

    /// <summary>
    /// The drawer does not hold as much unbarcoded jewellery at the piece's hallmark as the piece weighs.
    /// </summary>
    /// <remarks>
    /// A state conflict, not a validation failure: the request is well formed, the drawer is short. The
    /// goods were never taken in on a purchase, or more has been labelled out of them than arrived —
    /// which is exactly what the drawer's count is for.
    /// </remarks>
    public static readonly Error NotEnoughUnbarcodedGoods = Error.Conflict(
        "Product.UnbarcodedSource.NotEnough",
        "The drawer does not hold that much unbarcoded jewellery at this hallmark."
    );

    /// <summary>
    /// Raised when DbUpdateConcurrencyException is caught — the piece changed state under this write
    /// (<c>Product.State</c> is the token): sold at a till, trashed or restored while the request was
    /// on its way.
    /// </summary>
    public static readonly Error StateChanged = Error.Conflict(
        "Product.Conflict.StateChanged",
        "The product was changed by another operation. Please reload and try again."
    );

    public static readonly Error StoreForbidden = Error.Forbidden(
        "Product.StoreScoped.Forbidden",
        "You are not authorized to perform operations on products belonging to a different store."
    );
}
