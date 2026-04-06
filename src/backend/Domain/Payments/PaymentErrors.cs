namespace KuyumSmart.Domain.Payments;

/// <summary>
/// Domain errors for payment operations.
/// Following the pattern: {Entity}.{Feature}.{ErrorType}
/// </summary>
public static class PaymentErrors
{
    // Payment recording errors
    public static readonly Error InvalidAmount = Error.Validation(
        "Payment.Record.InvalidAmount",
        "Payment amount must be greater than zero."
    );

    public static readonly Error InvalidPaymentDate = Error.Validation(
        "Payment.Record.InvalidDate",
        "Payment date cannot be in the future."
    );

    public static readonly Error InvalidPaymentMethod = Error.Validation(
        "Payment.Record.InvalidMethod",
        "Invalid payment method specified."
    );

    public static readonly Error MissingTransactionReference = Error.Validation(
        "Payment.Record.MissingReference",
        "Transaction reference is required for bank transfers."
    );

    public static readonly Error PeriodAlreadyPaid = Error.Conflict(
        "Payment.Record.AlreadyPaid",
        "Subscription period has already been paid."
    );

    public static readonly Error DuplicatePayment = Error.Conflict(
        "Payment.Record.Duplicate",
        "Payment has already been recorded for this period."
    );

    public static readonly Error AmountMismatch = Error.Validation(
        "Payment.Record.AmountMismatch",
        "Payment amount does not match period amount."
    );

    // Payment retrieval errors
    public static readonly Error PaymentNotFound = Error.NotFound("Payment.Get.NotFound", "Payment not found.");

    public static readonly Error NoPaymentsForTenant = Error.NotFound(
        "Payment.Tenant.NoPayments",
        "No payments found for this tenant."
    );

    // Payment modification errors
    public static readonly Error CannotModifyProcessedPayment = Error.Validation(
        "Payment.Modify.AlreadyProcessed",
        "Cannot modify a payment that has already been processed."
    );

    public static readonly Error CannotDeletePaymentWithActivePeriod = Error.Validation(
        "Payment.Delete.ActivePeriod",
        "Cannot delete payment associated with an active subscription period."
    );
}
