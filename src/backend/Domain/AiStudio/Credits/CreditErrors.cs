namespace KuyumSmart.Domain.AiStudio.Credits;

/// <summary>
/// Domain errors for AI Studio credit wallet and package operations.
/// Pattern: {Entity}.{Feature}.{ErrorType}. DeveloperMessage is English (localized via AppTranslations by Code).
/// </summary>
public static class CreditErrors
{
    // ─── Consumption ──────────────────────────────────────────────────────────
    public static Error InsufficientBalance(int requested, int available) =>
        Error.Conflict(
            "Credit.Consume.InsufficientBalance",
            "Insufficient credit balance. Requested {0}, available {1}.",
            requested,
            available
        );

    public static readonly Error ConcurrencyConflict = Error.Conflict(
        "Credit.Consume.Concurrency",
        "Credit balance changed concurrently and the operation could not complete. Please retry."
    );

    // ─── Purchase ─────────────────────────────────────────────────────────────
    public static Error PackageNotFound(int id) =>
        Error.NotFound("Credit.Purchase.PackageNotFound", "Credit package with ID {0} was not found.", id);

    public static readonly Error PackageInactive = Error.Conflict(
        "Credit.Purchase.PackageInactive",
        "Credit package is inactive and cannot be purchased."
    );

    public static readonly Error DuplicateTransactionReference = Error.Conflict(
        "Credit.Purchase.DuplicateReference",
        "A payment with this transaction reference already exists."
    );

    // ─── Package management ───────────────────────────────────────────────────
    public static Error PackageNotFoundById(int id) =>
        Error.NotFound("Credit.Package.NotFound", "Credit package with ID {0} was not found.", id);

    public static Error DuplicatePackageName(string name) =>
        Error.Conflict("Credit.Package.DuplicateName", "A credit package named '{0}' already exists.", name);

    // ─── Authorization ────────────────────────────────────────────────────────

    public static readonly Error AccessDenied = Error.Forbidden(
        "Credit.Auth.AccessDenied",
        "You are not authorized to access this tenant's credit wallet."
    );
}
