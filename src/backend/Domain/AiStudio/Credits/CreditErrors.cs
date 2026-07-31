namespace KuyumSmart.Domain.AiStudio.Credits;

/// <summary>
/// Domain errors for AI Studio credit wallet and package operations.
/// Pattern: {Entity}.{Feature}.{ErrorType}. DeveloperMessage is English (localized via AppTranslations by Code).
/// </summary>
public static class CreditErrors
{
    // ─── Consumption ──────────────────────────────────────────────────────────
    public static Error InsufficientBalance(decimal requested, decimal available) =>
        Error.PaymentRequired(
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

    // ─── Grant (gift credits) ─────────────────────────────────────────────────
    public static Error TenantNotFound(int id) =>
        Error.NotFound("Credit.Grant.TenantNotFound", "Tenant with ID {0} was not found.", id);

    // ─── Authorization ────────────────────────────────────────────────────────

    public static readonly Error AccessDenied = Error.Forbidden(
        "Credit.Auth.AccessDenied",
        "You are not authorized to access this tenant's credit wallet."
    );
}
