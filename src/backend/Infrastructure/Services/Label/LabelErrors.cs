namespace KuyumSmart.Infrastructure.Services.Label;

internal static class LabelErrors
{
    public static readonly Error ProductNull = Error.Validation("Label.ProductNull", "Product cannot be null.");

    public static readonly Error ProductNameMissing = Error.Validation(
        "Label.ProductNameMissing",
        "Product name is required for label generation."
    );

    public static readonly Error ProductCodeMissing = Error.Validation(
        "Label.ProductCodeMissing",
        "Product code is required for label generation."
    );

    public static readonly Error PurityMissing = Error.Validation(
        "Label.PurityMissing",
        "Product purity is required for label generation."
    );

    public static readonly Error InvalidWeight = Error.Validation(
        "Label.InvalidWeight",
        "Product weight must be greater than zero."
    );

    public static readonly Error InvalidShortCode = Error.Validation(
        "Label.InvalidShortCode",
        "Short code cannot be empty."
    );

    public static readonly Error EmptyArray = Error.Validation("Label.EmptyArray", "Product array cannot be empty.");

    public static Error ArrayLengthMismatch(int productsLength, int shortCodesLength) =>
        Error.Validation(
            "Label.ArrayLengthMismatch",
            $"Product array length ({productsLength}) must match short code array length ({shortCodesLength})."
        );

    public static Error InvalidProductInArray(int index, string details) =>
        Error.Validation("Label.InvalidProductInArray", $"Product at index {index} is invalid: {details}");

    public static Error InvalidShortCodeInArray(int index) =>
        Error.Validation("Label.InvalidShortCodeInArray", $"Short code at index {index} is invalid: cannot be empty.");

    // No dynamic details — exception is already captured by logger.LogError.
    // Exposing raw ex.Message risks leaking internal file paths or library internals.
    public static readonly Error GenerationFailed = Error.Failure(
        "Label.GenerationFailed",
        "PDF generation failed. Please try again."
    );
}
