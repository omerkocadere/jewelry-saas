namespace KuyumSmart.Domain.Transfers;

public static class TransferRequestErrors
{
    public static Error NotFound(int id) =>
        Error.NotFound("TransferRequest.NotFound", "Transfer request with ID {0} was not found.", id);

    public static readonly Error NotPending = Error.Conflict(
        "TransferRequest.Conflict.NotPending",
        "The transfer request is no longer pending."
    );

    public static readonly Error SameStore = Error.Validation(
        "TransferRequest.SameStore",
        "Target store must differ from source store."
    );

    public static readonly Error MixedSourceStores = Error.Validation(
        "TransferRequest.MixedSourceStores",
        "All products must belong to the same source store."
    );

    public static readonly Error TargetStoreNotFound = Error.NotFound(
        "TransferRequest.TargetStoreNotFound",
        "Target store not found."
    );

    public static readonly Error Forbidden = Error.Forbidden(
        "TransferRequest.Forbidden",
        "You are not authorized to review this transfer request."
    );

    public static Error ProductsNotFound(int count) =>
        Error.NotFound(
            "TransferRequest.ProductsNotFound",
            "{0} product(s) were not found or are ineligible for transfer.",
            count
        );

    public static readonly Error NoProducts = Error.Validation(
        "TransferRequest.NoProducts",
        "At least one product must be selected."
    );

    /// <summary>
    /// Raised when DbUpdateConcurrencyException is caught — another operation already changed
    /// the RowVersion, meaning a concurrent Approve/Reject/Cancel won the race.
    /// </summary>
    public static readonly Error StatusChanged = Error.Conflict(
        "TransferRequest.Conflict.StatusChanged",
        "The transfer request status was changed by another operation. Please reload and try again."
    );

    public static readonly Error ProductsNotFromAssignedStore = Error.Forbidden(
        "TransferRequest.Create.ProductsNotFromAssignedStore",
        "You can only transfer products from your assigned store."
    );

    /// <summary>
    /// Raised when one or more products are already referenced by another Pending transfer request
    /// in the same tenant. Allows the caller to show which specific product codes are blocked.
    /// </summary>
    public static Error ProductsAlreadyInPendingTransfer(IEnumerable<string> codes) =>
        Error.Conflict(
            "TransferRequest.Create.ProductsAlreadyPending",
            "Products {0} already have a pending transfer request.",
            string.Join(", ", codes)
        );
}
